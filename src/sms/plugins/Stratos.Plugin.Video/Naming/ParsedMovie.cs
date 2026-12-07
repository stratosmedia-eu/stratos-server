// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Items;

namespace Stratos.Plugin.Video.Naming;

/// <summary>What the Video plugin reads from the path of a movie file or folder.</summary>
/// <param name="Title">The title, without year, id tags, or release tags.</param>
/// <param name="Year">The release year, or <c>null</c>.</param>
/// <param name="ExternalIds">The ids from <c>{tmdb-123}</c>-style tags, or <see cref="ExternalIdsDto.Empty"/>.</param>
/// <param name="PartNumber">The part (1-based) when the movie is split over several files, or <c>null</c>.</param>
/// <param name="VersionName">The edition or version (<c>Director's Cut</c>, <c>1080p</c>) of a file that shares its movie folder with others, or <c>null</c>.</param>
/// <param name="GroupFolders">The grouping folders above the movie (<c>Korean</c> in <c>Korean/Movie (2020)/Movie.mkv</c>), outermost first, without id tags and without folders that only name the kind of content (<c>Movies</c>); empty when there are none.</param>
internal sealed record ParsedMovie(
    string Title,
    int? Year,
    ExternalIdsDto ExternalIds,
    int? PartNumber,
    string? VersionName,
    IReadOnlyList<string> GroupFolders);
