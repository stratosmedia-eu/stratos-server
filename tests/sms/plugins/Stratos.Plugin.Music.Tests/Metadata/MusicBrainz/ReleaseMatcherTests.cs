// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Stratos.Plugin.Music.Metadata.MusicBrainz;

namespace Stratos.Plugin.Music.Tests.Metadata.MusicBrainz;

/// <summary>Tests for <see cref="ReleaseMatcher"/>: careful matching of search results to an album.</summary>
public sealed class ReleaseMatcherTests
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    private static readonly IReadOnlyList<MbRelease> _arrival =
        JsonSerializer.Deserialize<MbReleaseSearch>(FakeHttpHandler.Fixture("mb-search-arrival.json"), _json)?.Releases ?? [];

    /// <summary>Verifies that among equal matches the release with the library's track count wins, else the best scored.</summary>
    /// <param name="trackCount">The album's tracks in the library.</param>
    /// <param name="expected">The release expected.</param>
    [Theory]
    [InlineData(2, "33333333-3333-4333-8333-333333333333")]
    [InlineData(12, "11111111-1111-4111-8111-111111111111")]
    [InlineData(7, "11111111-1111-4111-8111-111111111111")]
    public void Pick_SameTitleAndArtist_PrefersTheTrackCount(int trackCount, string expected)
    {
        // Act
        var picked = ReleaseMatcher.Pick(_arrival, "arrival", "ABBA", trackCount, 90);

        // Assert
        picked!.Id.Should().Be(Guid.Parse(expected));
    }

    /// <summary>Verifies that another artist, another title, or a low score is no match; and that a compilation matches by title alone.</summary>
    [Fact]
    public void Pick_WrongArtistTitleOrScore_IsNone()
    {
        // Act
        var otherArtist = ReleaseMatcher.Pick(_arrival, "Arrival", "Björk", 2, 90);
        var otherTitle = ReleaseMatcher.Pick(_arrival, "Voulez-Vous", "ABBA", 2, 90);
        var strict = ReleaseMatcher.Pick([_arrival[2]], "Arrival", "Someone Else", 2, 96);
        var compilation = ReleaseMatcher.Pick([_arrival[2]], "Arrival", null, 2, 90);

        // Assert
        (otherArtist, otherTitle, strict).Should().Be((null, null, null));
        compilation!.Id.Should().Be(Guid.Parse("44444444-4444-4444-8444-444444444444"));
    }
}
