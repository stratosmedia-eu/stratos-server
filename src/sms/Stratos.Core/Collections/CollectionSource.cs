// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Collections;

/// <summary>
/// Where an automatic collection comes from (COLL-02): a kind of source and the identifier there. One source key makes
/// one collection on the server.
/// </summary>
/// <param name="Kind">The kind of source, as plugins name it (<see cref="TmdbCollection"/>, <see cref="ComicStoryArc"/>).</param>
/// <param name="Key">The identifier at the source: the TMDb collection id, the normalized story arc name.</param>
public sealed record CollectionSource(string Kind, string Key)
{
    /// <summary>A TMDb film collection (<c>belongs_to_collection.id</c>).</summary>
    public const string TmdbCollection = "tmdbCollection";

    /// <summary>A comic story arc from ComicInfo.xml (<c>StoryArc</c>).</summary>
    public const string ComicStoryArc = "comicStoryArc";

    /// <summary>A comic series group from ComicInfo.xml (<c>SeriesGroup</c>).</summary>
    public const string ComicSeriesGroup = "comicSeriesGroup";

    /// <summary>The longest kind or key.</summary>
    public const int MaxLength = 200;
}
