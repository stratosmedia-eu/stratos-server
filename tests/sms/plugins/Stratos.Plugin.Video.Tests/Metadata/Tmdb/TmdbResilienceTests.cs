// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics;
using System.Net;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Items;
using static Stratos.Plugin.Video.Tests.Metadata.Tmdb.FakeTmdbHandler;

namespace Stratos.Plugin.Video.Tests.Metadata.Tmdb;

/// <summary>Tests retries, <c>Retry-After</c>, timeouts, and the rate limit of the TMDb HTTP client (real timers, tiny delays).</summary>
public sealed class TmdbResilienceTests
{
    private static MetadataRequest Movie(string tmdbId) =>
        new(new ItemIdentity(ItemKind.Movie, "x")
        {
            ExternalIds = new ExternalIdsDto([KeyValuePair.Create("tmdb", tmdbId)]),
        });

    /// <summary>Verifies that a 429 with <c>Retry-After</c> is retried after the pause TMDb asked for, and then succeeds.</summary>
    [Fact]
    public async Task GetMetadataAsync_429WithRetryAfter_WaitsAndRetries()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("movie/900001", Status(HttpStatusCode.TooManyRequests, retryAfterSeconds: 1), Json("movie-900001.json"));
        var clock = Stopwatch.StartNew();

        // Act
        var result = await host.Provider.GetMetadataAsync(Movie("900001"), TestContext.Current.CancellationToken);
        clock.Stop();

        // Assert
        result.IsFound.Should().BeTrue();
        host.Handler.Count("movie/900001").Should().Be(2);
        clock.ElapsedMilliseconds.Should().BeGreaterThanOrEqualTo(900, "Retry-After asked for one second, while the configured backoff is one millisecond");
    }

    /// <summary>Verifies that a 429 that never goes away ends as "unavailable" after the configured number of retries.</summary>
    [Fact]
    public async Task GetMetadataAsync_429Forever_IsUnavailableAfterTheRetries()
    {
        // Arrange
        using var host = TmdbTestHost.Create(new Dictionary<string, string?> { ["MaxRetries"] = "2" });
        host.Handler.On("movie/900001", Status(HttpStatusCode.TooManyRequests, retryAfterSeconds: 0));

        // Act
        var result = await host.Provider.GetMetadataAsync(Movie("900001"), TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(MetadataStatus.Unavailable);
        result.Reason.Should().Contain("429");
        host.Handler.Count("movie/900001").Should().Be(3, "one try and two retries");
    }

    /// <summary>Verifies that server errors are retried with backoff and a later success is used.</summary>
    [Fact]
    public async Task GetMetadataAsync_ServerErrorsThenSuccess_Retries()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("movie/900001", Status(HttpStatusCode.InternalServerError), Status(HttpStatusCode.BadGateway), Json("movie-900001.json"));

        // Act
        var result = await host.Provider.GetMetadataAsync(Movie("900001"), TestContext.Current.CancellationToken);

        // Assert
        result.IsFound.Should().BeTrue();
        host.Handler.Count("movie/900001").Should().Be(3);
    }

    /// <summary>Verifies that a request that does not answer in time is "unavailable", not an exception, and does not hang.</summary>
    [Fact]
    public async Task GetMetadataAsync_ServerThatNeverAnswers_TimesOutAsUnavailable()
    {
        // Arrange
        using var host = TmdbTestHost.Create(new Dictionary<string, string?> { ["RequestTimeout"] = "00:00:00.200", ["MaxRetries"] = "0" });
        host.Handler.OnAsync("movie/900001", async token =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var clock = Stopwatch.StartNew();

        // Act
        var result = await host.Provider.GetMetadataAsync(Movie("900001"), TestContext.Current.CancellationToken);
        clock.Stop();

        // Assert
        result.Status.Should().Be(MetadataStatus.Unavailable);
        result.Reason.Should().NotBeNullOrWhiteSpace().And.NotContain(TmdbTestHost.FakeKey);
        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10));
        host.LogText.Should().NotContain(TmdbTestHost.FakeKey);
    }

    /// <summary>Verifies that cancelling the caller's token is passed on as a cancellation and is not reported as "unavailable".</summary>
    [Fact]
    public async Task GetMetadataAsync_CallerCancels_ThrowsOperationCanceled()
    {
        // Arrange
        using var host = TmdbTestHost.Create(new Dictionary<string, string?> { ["MaxRetries"] = "0" });
        host.Handler.OnAsync("movie/900001", async token =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.CancelAfter(TimeSpan.FromMilliseconds(100));

        // Act
        var act = () => host.Provider.GetMetadataAsync(Movie("900001"), cancellation.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    /// <summary>Verifies the rate limit: with two requests per second, four requests cannot all go out within the first second.</summary>
    [Fact]
    public async Task GetMetadataAsync_MoreRequestsThanTheRate_AreSpreadOut()
    {
        // Arrange
        using var host = TmdbTestHost.Create(new Dictionary<string, string?> { ["RequestsPerSecond"] = "2" });
        host.Handler.On("movie/", Json("movie-900001.json"));
        var clock = Stopwatch.StartNew();

        // Act
        foreach (var id in new[] { "900011", "900012", "900013", "900014" })
        {
            (await host.Provider.GetMetadataAsync(Movie(id), TestContext.Current.CancellationToken)).IsFound.Should().BeTrue();
        }

        clock.Stop();

        // Assert
        clock.ElapsedMilliseconds.Should().BeGreaterThanOrEqualTo(900);
        host.Handler.Requests.Should().HaveCount(4);
    }

    /// <summary>Verifies that settings the HTTP pipeline would refuse (no retries, a zero timeout) fall back to usable values instead of throwing on every lookup.</summary>
    [Fact]
    public async Task GetMetadataAsync_ZeroRetriesAndZeroTimeout_StillWorks()
    {
        // Arrange
        using var host = TmdbTestHost.Create(new Dictionary<string, string?>
        {
            ["MaxRetries"] = "0",
            ["RequestTimeout"] = "00:00:00",
            ["TotalTimeout"] = "-00:00:01",
        });
        host.Handler.On("movie/900001", Json("movie-900001.json"));

        // Act
        var result = await host.Provider.GetMetadataAsync(Movie("900001"), TestContext.Current.CancellationToken);

        // Assert
        result.IsFound.Should().BeTrue();
    }
}
