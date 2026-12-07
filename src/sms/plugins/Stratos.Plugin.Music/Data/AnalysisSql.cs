// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Data;

/// <summary>The statements of the analysis store in one database's dialect, in the provider folders (D-15).</summary>
internal sealed record AnalysisSql
{
    /// <summary>Gets the select of one track's analysis (parameter <c>@Id</c>).</summary>
    public required string SelectTrack { get; init; }

    /// <summary>Gets the select of several tracks' analyses (parameter <c>@Ids</c>, a list the dialect expands).</summary>
    public required string SelectTracks { get; init; }

    /// <summary>Gets the insert or update of a track's analysis.</summary>
    public required string UpsertTrack { get; init; }

    /// <summary>Gets the select of an album's loudness (parameter <c>@Id</c>).</summary>
    public required string SelectAlbum { get; init; }

    /// <summary>Gets the insert or update of an album's loudness.</summary>
    public required string UpsertAlbum { get; init; }

    /// <summary>Gets whether the ID list parameter is sent as a JSON text (SQLite's <c>json_each</c>) instead of an array.</summary>
    public required bool IdsAsJson { get; init; }
}
