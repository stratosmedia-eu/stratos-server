// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics;
using System.Net;
using Stratos.Plugin.Music.Metadata.MusicBrainz;

namespace Stratos.Plugin.Music.Tests.Metadata.MusicBrainz;

/// <summary>Tests for <see cref="MusicBrainzClient"/> against recorded answers (MUS-03).</summary>
public sealed class MusicBrainzClientTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that a search sends a quoted query and the User-Agent MusicBrainz asks for, reads the releases, and is cached.</summary>
    [Fact]
    public async Task SearchReleasesAsync_TwiceTheSame_AsksOnceWithUserAgent()
    {
        // Arrange
        using var host = MusicBrainzTestHost.Create();
        host.Handler.On("release/?query=", FakeHttpHandler.Json("mb-search-arrival.json"));

        // Act
        var first = await host.Client.SearchReleasesAsync("Arrival", "ABBA", Cancel);
        var second = await host.Client.SearchReleasesAsync("Arrival", "ABBA", Cancel);

        // Assert
        first.Value!.Releases.Should().HaveCount(3);
        first.Value.Releases![0].ReleaseGroup!.Id.Should().Be(Guid.Parse("22222222-2222-4222-8222-222222222222"));
        second.Value.Should().BeSameAs(first.Value);
        var request = host.Handler.Requests.Should().ContainSingle().Subject;
        Uri.UnescapeDataString(request.Uri.Query).Should().Contain("query=release:\"Arrival\" AND artist:\"ABBA\"").And.Contain("fmt=json");
        request.UserAgent.Should().Be("StratosMediaServer/0.1 ( admin@example.test )");
    }

    /// <summary>Verifies that requests keep the configured pace: three lookups take at least two intervals.</summary>
    [Fact]
    public async Task GetReleaseAsync_ThreeLookups_KeepOnePerInterval()
    {
        // Arrange
        using var host = MusicBrainzTestHost.Create(new Dictionary<string, string?> { ["MinRequestInterval"] = "00:00:00.300" });
        host.Handler.On("release/", FakeHttpHandler.Json("mb-release-wall.json"));
        var clock = Stopwatch.StartNew();

        // Act
        foreach (var _ in Enumerable.Range(0, 3))
        {
            await host.Client.GetReleaseAsync(Guid.CreateVersion7(), Cancel);
        }

        // Assert
        clock.Elapsed.Should().BeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(550), "the second and third request each wait about 300 ms");
        host.Handler.Requests.Should().HaveCount(3);
    }

    /// <summary>Verifies that a release lookup reads the release group and the media, and asks for them.</summary>
    [Fact]
    public async Task GetReleaseAsync_Found_ReadsGroupAndMedia()
    {
        // Arrange
        using var host = MusicBrainzTestHost.Create();
        host.Handler.On("release/a1b2c3d4-0000-4000-8000-000000000001", FakeHttpHandler.Json("mb-release-wall.json"));

        // Act
        var found = await host.Client.GetReleaseAsync(Guid.Parse("a1b2c3d4-0000-4000-8000-000000000001"), Cancel);

        // Assert
        found.Value!.ReleaseGroup!.PrimaryType.Should().Be("Album");
        found.Value.TotalTracks.Should().Be(26);
        ReleaseMatcher.Credit(found.Value).Should().Be("Pink Floyd");
        host.Handler.Requests[0].Uri.Query.Should().Contain("inc=release-groups+artist-credits+media");
    }

    /// <summary>Verifies the answers that are not a release: 404 is nothing found (and cached), 503 is retried, and a switched-off client asks nobody.</summary>
    [Fact]
    public async Task GetAsync_NotFoundRetryAndOff_AreTold()
    {
        // Arrange
        using var host = MusicBrainzTestHost.Create();
        host.Handler.On("release/00000000-0000-4000-8000-000000000404", FakeHttpHandler.Status(HttpStatusCode.NotFound));
        host.Handler.On("release/00000000-0000-4000-8000-000000000503", FakeHttpHandler.Status(HttpStatusCode.ServiceUnavailable), FakeHttpHandler.Json("mb-release-wall.json"));
        using var off = MusicBrainzTestHost.Create(new Dictionary<string, string?> { ["Enabled"] = "false" });

        // Act
        var missing = await host.Client.GetReleaseAsync(Guid.Parse("00000000-0000-4000-8000-000000000404"), Cancel);
        var missingAgain = await host.Client.GetReleaseAsync(Guid.Parse("00000000-0000-4000-8000-000000000404"), Cancel);
        var retried = await host.Client.GetReleaseAsync(Guid.Parse("00000000-0000-4000-8000-000000000503"), Cancel);
        var switchedOff = await off.Client.GetReleaseAsync(Guid.CreateVersion7(), Cancel);

        // Assert
        (missing.Value, missing.IsUnavailable, missingAgain.Value).Should().Be((null, false, null));
        retried.Value.Should().NotBeNull();
        host.Handler.Requests.Should().HaveCount(3, "one 404 (then cached), one 503 and its retry");
        switchedOff.IsUnavailable.Should().BeTrue();
        off.Handler.Requests.Should().BeEmpty();
    }

    /// <summary>Verifies that quotes and backslashes in a title cannot break out of the query phrase.</summary>
    [Fact]
    public void Quote_SpecialCharacters_AreEscaped()
    {
        // Act
        var quoted = MusicBrainzClient.Quote("12\" Mix \\ \"B-Side\"");

        // Assert
        quoted.Should().Be("\"12\\\" Mix \\\\ \\\"B-Side\\\"\"");
    }
}
