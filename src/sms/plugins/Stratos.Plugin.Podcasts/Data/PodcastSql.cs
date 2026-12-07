// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Podcasts.Data;

/// <summary>
/// The statements of <see cref="PodcastStore"/> in one database's dialect. The text lives in the provider folders
/// (<c>Data/Postgres</c>, <c>Data/Sqlite</c>), so this plugin keeps its SQL per provider like the server does (D-15).
/// </summary>
/// <remarks>Every statement takes and returns the same parameters and columns in both dialects.</remarks>
internal sealed record PodcastSql
{
    /// <summary>Gets the provider name (<c>postgres</c>, <c>sqlite</c>).</summary>
    public required string Provider { get; init; }

    /// <summary>Gets the select of a podcast's ID by library and feed address.</summary>
    public required string SelectShowIdByFeedUrl { get; init; }

    /// <summary>Gets the select of a podcast's details (<c>@Id</c>).</summary>
    public required string SelectShow { get; init; }

    /// <summary>Gets the insert or update of a podcast's details.</summary>
    public required string UpsertShow { get; init; }

    /// <summary>Gets the select of the podcasts due for a refresh (<c>@Now</c>, <c>@Limit</c>), the longest overdue first.</summary>
    public required string SelectDueShows { get; init; }

    /// <summary>Gets the select of a podcast's episode IDs by feed identifier (<c>@Id</c>).</summary>
    public required string SelectEpisodeIds { get; init; }

    /// <summary>Gets the select of an episode's details (<c>@Id</c>).</summary>
    public required string SelectEpisode { get; init; }

    /// <summary>Gets the insert or update of an episode's details.</summary>
    public required string UpsertEpisode { get; init; }
}
