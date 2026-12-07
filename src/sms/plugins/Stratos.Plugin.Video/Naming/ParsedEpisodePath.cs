// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record replaces EpisodePathParserResult, 2026-10-11.
// Derived from: jellyfin/Emby.Naming/TV/EpisodePathParserResult.cs @ 83d0d0e

namespace Stratos.Plugin.Video.Naming;

/// <summary>What the episode expressions found in one path. Season and episode numbers are as written in the name.</summary>
/// <param name="SeriesName">The series name found in the file name, if it carries one.</param>
/// <param name="SeasonNumber">The season number, or <c>null</c> for absolute numbering and daily shows.</param>
/// <param name="EpisodeNumber">The first episode number, or <c>null</c> for a daily show.</param>
/// <param name="EndingEpisodeNumber">The last episode of a multi-episode file, or <c>null</c> for a single episode.</param>
/// <param name="Date">The air date of a daily show (<c>Show 2023 07 14.mkv</c>), or <c>null</c>.</param>
internal sealed record ParsedEpisodePath(
    string? SeriesName,
    int? SeasonNumber,
    int? EpisodeNumber,
    int? EndingEpisodeNumber,
    DateOnly? Date)
{
    /// <summary>Gets a value indicating whether the path is a daily episode identified by its air date.</summary>
    public bool IsByDate => Date is not null;
}
