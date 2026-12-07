// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Net;
using Stratos.Core.Metadata;
using Stratos.Plugin.Video.Metadata.Tmdb;
using static Stratos.Plugin.Video.Tests.Metadata.Tmdb.FakeTmdbHandler;

namespace Stratos.Plugin.Video.Tests.Metadata.Tmdb;

/// <summary>Tests that TMDb answers are kept across restarts with a staggered refresh date (GAPS #10, VID-02.8, D-08).</summary>
public sealed class TmdbStoredResponseTests
{
    private const string Path = "movie/900001?language=en";

    /// <summary>Verifies that a second host (a restart) with the same store does not ask TMDb again.</summary>
    [Fact]
    public async Task GetAsync_StoredAnswerAfterRestart_IsNotFetchedAgain()
    {
        // Arrange
        var store = new MemoryResponseStore();
        using (var first = TmdbTestHost.Create(store: store))
        {
            first.Handler.On("movie/900001", Json("movie-900001.json"));
            (await first.Client.GetAsync<TmdbMovie>(Path, TestContext.Current.CancellationToken)).Outcome.Should().Be(TmdbOutcome.Ok);
        }

        using var second = TmdbTestHost.Create(store: store);
        second.Handler.On("movie/900001", Json("movie-900001.json"));

        // Act
        var result = await second.Client.GetAsync<TmdbMovie>(Path, TestContext.Current.CancellationToken);

        // Assert
        result.Outcome.Should().Be(TmdbOutcome.Ok);
        result.Value!.Title.Should().NotBeNullOrEmpty();
        second.Handler.Count("movie/900001").Should().Be(0);
    }

    /// <summary>Verifies that the first fetch gets a date between month 1 and month 6, and that no key reaches the store.</summary>
    [Fact]
    public async Task GetAsync_FirstFetch_StoresADateInMonthsOneToSix()
    {
        // Arrange
        var store = new MemoryResponseStore();
        using var host = TmdbTestHost.Create(store: store);
        host.Handler.On("movie/900001", Json("movie-900001.json"));
        var fetched = host.Clock.GetUtcNow();

        // Act
        await host.Client.GetAsync<TmdbMovie>(Path, TestContext.Current.CancellationToken);

        // Assert
        var row = store.Rows.Values.Single();
        row.FetchedAt.Should().Be(fetched);
        (row.NextRefreshAt - fetched).Should().BeGreaterThanOrEqualTo(TimeSpan.FromDays(30)).And.BeLessThan(TimeSpan.FromDays(181));
        row.RequestKey.Should().Be(Path);
        (row.Body ?? string.Empty).Should().NotContain(TmdbTestHost.FakeKey);
    }

    /// <summary>Verifies that a stored answer past its refresh date is fetched again, and the next date is about six months on.</summary>
    [Fact]
    public async Task GetAsync_DueAnswer_IsFetchedAgainAndRescheduled()
    {
        // Arrange
        var store = new MemoryResponseStore();
        using var host = TmdbTestHost.Create(store: store);
        host.Handler.On("movie/900001", Json("movie-900001.json"), Json("movie-900001.json"));
        await host.Client.GetAsync<TmdbMovie>(Path, TestContext.Current.CancellationToken);
        host.Clock.Advance(TimeSpan.FromDays(182));

        // Act
        await host.Client.GetAsync<TmdbMovie>(Path, TestContext.Current.CancellationToken);

        // Assert
        host.Handler.Count("movie/900001").Should().Be(2);
        var row = store.Rows.Values.Single();
        (row.NextRefreshAt - row.FetchedAt).Should().BeGreaterThanOrEqualTo(TimeSpan.FromDays(175)).And.BeLessThan(TimeSpan.FromDays(181));
    }

    /// <summary>Verifies that TMDb saying "not found" is kept too, and that a restart does not ask again.</summary>
    [Fact]
    public async Task GetAsync_NotFound_IsStoredAndNotAskedAgain()
    {
        // Arrange
        var store = new MemoryResponseStore();
        using (var first = TmdbTestHost.Create(store: store))
        {
            first.Handler.On("movie/900001", Status(HttpStatusCode.NotFound));
            (await first.Client.GetAsync<TmdbMovie>(Path, TestContext.Current.CancellationToken)).Outcome.Should().Be(TmdbOutcome.NotFound);
        }

        using var second = TmdbTestHost.Create(store: store);
        second.Handler.On("movie/900001", Json("movie-900001.json"));

        // Act
        var result = await second.Client.GetAsync<TmdbMovie>(Path, TestContext.Current.CancellationToken);

        // Assert
        result.Outcome.Should().Be(TmdbOutcome.NotFound);
        second.Handler.Count("movie/900001").Should().Be(0);
    }

    /// <summary>Verifies that answers older than TMDb's limit are removed and never served, even if their date says otherwise.</summary>
    [Fact]
    public async Task GetAsync_AnswerOlderThanTheLimit_IsRemovedAndFetchedAgain()
    {
        // Arrange
        var store = new MemoryResponseStore();
        using var host = TmdbTestHost.Create(store: store);
        var now = host.Clock.GetUtcNow();
        store.Rows[Path] = new StoredProviderResponse("tmdb", Path, "{\"title\":\"Old\"}", now.AddDays(-200), now.AddDays(10));
        host.Handler.On("movie/900001", Json("movie-900001.json"));

        // Act
        var result = await host.Client.GetAsync<TmdbMovie>(Path, TestContext.Current.CancellationToken);

        // Assert
        result.Value!.Title.Should().NotBe("Old");
        host.Handler.Count("movie/900001").Should().Be(1);
    }

    /// <summary>Verifies that the schedule is stable for a request and spreads many requests over months 1 to 6.</summary>
    [Fact]
    public void Next_ManyRequests_AreStableAndSpread()
    {
        // Arrange
        var at = new DateTimeOffset(2026, 11, 6, 0, 0, 0, TimeSpan.Zero);
        var keys = Enumerable.Range(0, 3000).Select(i => $"movie/{i}?language=en").ToArray();

        // Act
        var months = keys.Select(key => (int)((TmdbRefreshSchedule.Next(key, at, true) - at).TotalDays / 30)).GroupBy(m => m).ToDictionary(g => g.Key, g => g.Count());

        // Assert
        TmdbRefreshSchedule.Next(keys[0], at, true).Should().Be(TmdbRefreshSchedule.Next(keys[0], at, true));
        months.Keys.Should().BeEquivalentTo([1, 2, 3, 4, 5]);
        months.Values.Should().OnlyContain(count => count > 300);
        keys.Should().OnlyContain(key => TmdbRefreshSchedule.Next(key, at, false) - at < TmdbRefreshSchedule.Limit);
    }

    private sealed class MemoryResponseStore : IProviderResponseStore
    {
        public ConcurrentDictionary<string, StoredProviderResponse> Rows { get; } = new();

        public Task<StoredProviderResponse?> GetAsync(string provider, string requestKey, CancellationToken cancellationToken = default) =>
            Task.FromResult(Rows.GetValueOrDefault(requestKey));

        public Task SetAsync(StoredProviderResponse response, CancellationToken cancellationToken = default)
        {
            Rows[response.RequestKey] = response;
            return Task.CompletedTask;
        }

        public Task<int> DeleteFetchedBeforeAsync(string provider, DateTimeOffset fetchedBefore, CancellationToken cancellationToken = default)
        {
            var old = Rows.Where(pair => pair.Value.FetchedAt < fetchedBefore).Select(pair => pair.Key).ToArray();
            foreach (var key in old)
            {
                Rows.TryRemove(key, out _);
            }

            return Task.FromResult(old.Length);
        }
    }
}
