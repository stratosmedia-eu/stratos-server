// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Items;

namespace Stratos.Plugin.Video.Naming;

/// <summary>What the Video plugin reads from the path of a television episode file.</summary>
/// <param name="SeriesName">The series name from the series folder (or, without one, from the file name), or <c>null</c> when the path names no series.</param>
/// <param name="SeriesYear">The first-air year from <c>Show (2019)</c>, or <c>null</c>.</param>
/// <param name="SeriesExternalIds">The ids from <c>{tvdb-123}</c>-style tags on the series folder, or <see cref="ExternalIdsDto.Empty"/>.</param>
/// <param name="SeasonNumber">The season, from the file name or else the season folder; <c>null</c> when the path has none (anime with absolute numbers, daily shows).</param>
/// <param name="EpisodeNumber">The episode number; with no <paramref name="SeasonNumber"/> it is an absolute number. <c>null</c> for a daily show.</param>
/// <param name="EndingEpisodeNumber">The last episode of a multi-episode file (<c>S01E01-E02</c>), or <c>null</c>.</param>
/// <param name="AirDate">The air date of a daily show, or <c>null</c>.</param>
/// <param name="GroupFolders">The grouping folders above the series folder, outermost first (<c>Animated</c> in <c>Animated/Batman TAS/Season 1/…</c>), without id tags; empty when there are none.</param>
internal sealed record ParsedTvEpisode(
    string? SeriesName,
    int? SeriesYear,
    ExternalIdsDto SeriesExternalIds,
    int? SeasonNumber,
    int? EpisodeNumber,
    int? EndingEpisodeNumber,
    DateOnly? AirDate,
    IReadOnlyList<string> GroupFolders)
{
    /// <summary>Gets a value indicating whether the episode is a special (season 0).</summary>
    public bool IsSpecial => SeasonNumber == 0;

    /// <summary>Gets a value indicating whether <see cref="EpisodeNumber"/> counts from the start of the series (no season given).</summary>
    public bool IsAbsolutelyNumbered => SeasonNumber is null && EpisodeNumber is not null;
}
