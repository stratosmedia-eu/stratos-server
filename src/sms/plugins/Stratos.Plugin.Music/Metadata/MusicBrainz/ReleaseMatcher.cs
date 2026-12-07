// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Music.Model;

namespace Stratos.Plugin.Music.Metadata.MusicBrainz;

/// <summary>
/// Picks the release a search found for an album, or none. Careful by design: a wrong match puts the wrong cover and IDs
/// on an album, while no match only leaves it as tagged.
/// </summary>
internal static class ReleaseMatcher
{
    /// <summary>Picks a release.</summary>
    /// <param name="candidates">The search results, best first.</param>
    /// <param name="title">The album title.</param>
    /// <param name="albumArtist">The album artist credit; <c>null</c> for a compilation.</param>
    /// <param name="trackCount">The album's tracks in the library, which prefers the release with as many.</param>
    /// <param name="minScore">The lowest search score taken.</param>
    /// <returns>The release, or <c>null</c> when none is close enough.</returns>
    /// <remarks>
    /// A candidate needs the score, the same title (case and spacing aside), and, unless the album is a compilation,
    /// an artist credit equal to the album artist or naming it. Among those, one with the library's track count wins,
    /// else the best scored.
    /// </remarks>
    public static MbRelease? Pick(IReadOnlyList<MbRelease> candidates, string title, string? albumArtist, int trackCount, int minScore)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(title);
        var wantedTitle = MusicText.Fold(title);
        var wantedArtist = MusicText.Fold(albumArtist);
        var matches = candidates
            .Where(release => (release.Score ?? 0) >= minScore && MusicText.Fold(release.Title) == wantedTitle)
            .Where(release => wantedArtist is null || CreditMatches(release, wantedArtist))
            .ToArray();
        return matches.FirstOrDefault(release => release.TotalTracks == trackCount) ?? matches.FirstOrDefault();
    }

    /// <summary>Joins a credit as shown: names and join phrases ("Simon &amp; Garfunkel").</summary>
    /// <param name="release">The release.</param>
    /// <returns>The credit, or <c>null</c> when it has none.</returns>
    public static string? Credit(MbRelease release) =>
        release.ArtistCredit is { Count: > 0 } credit
            ? MusicText.Clean(string.Concat(credit.Select(part => (part.Name ?? part.Artist?.Name) + part.JoinPhrase)))
            : null;

    private static bool CreditMatches(MbRelease release, string wantedArtist) =>
        MusicText.Fold(Credit(release)) == wantedArtist
        || (release.ArtistCredit ?? []).Any(part => MusicText.Fold(part.Name) == wantedArtist || MusicText.Fold(part.Artist?.Name) == wantedArtist);
}
