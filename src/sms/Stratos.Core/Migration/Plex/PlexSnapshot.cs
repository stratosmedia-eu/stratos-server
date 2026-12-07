// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Migration.Plex;

/// <summary>What the importer reads from a copy of a Plex library database (MIG-01.2). Plex's own numbers, nothing of Stratos.</summary>
/// <param name="Items">Movies, shows, seasons and episodes.</param>
/// <param name="WatchStates">One row per account and item guid.</param>
/// <param name="Markers">Intro and credits markers.</param>
/// <param name="Collections">Collections with their members.</param>
/// <param name="Playlists">Playlists with their members.</param>
/// <param name="AccountIds">The Plex accounts that have a watch state; names are never read.</param>
public sealed record PlexSnapshot(
    IReadOnlyList<PlexItem> Items,
    IReadOnlyList<PlexWatchState> WatchStates,
    IReadOnlyList<PlexMarker> Markers,
    IReadOnlyList<PlexCollectionGroup> Collections,
    IReadOnlyList<PlexPlaylist> Playlists,
    IReadOnlyList<long> AccountIds);

/// <summary>The kinds of item the importer matches.</summary>
public enum PlexItemKind
{
    /// <summary>A film.</summary>
    Movie,

    /// <summary>A TV show.</summary>
    Show,

    /// <summary>A season of a show.</summary>
    Season,

    /// <summary>An episode of a season.</summary>
    Episode,
}

/// <summary>One Plex item.</summary>
/// <param name="Id">Plex's row ID.</param>
/// <param name="Kind">The kind.</param>
/// <param name="ParentId">The row ID of the season (for an episode) or the show (for a season).</param>
/// <param name="ItemGuid">The guid under which watch states are kept.</param>
/// <param name="Index">The season or episode number, when Plex has one.</param>
/// <param name="ExternalIds">Provider keys (<c>tmdb</c>, <c>imdb</c>, <c>tvdb</c>) to IDs.</param>
/// <param name="Files">The files, one per version or part.</param>
/// <param name="PosterUrl">The user-chosen poster address, when there is one.</param>
public sealed record PlexItem(
    long Id,
    PlexItemKind Kind,
    long? ParentId,
    string ItemGuid,
    int? Index,
    IReadOnlyDictionary<string, string> ExternalIds,
    IReadOnlyList<PlexFile> Files,
    string? PosterUrl);

/// <summary>A file of a Plex item.</summary>
/// <param name="Path">The full path as Plex sees it.</param>
/// <param name="SizeBytes">The size in bytes.</param>
public sealed record PlexFile(string Path, long SizeBytes);

/// <summary>One account's state for one item guid.</summary>
/// <param name="AccountId">The Plex account.</param>
/// <param name="ItemGuid">The item's guid.</param>
/// <param name="ViewOffsetMs">Where the account stopped, in milliseconds.</param>
/// <param name="ViewCount">How often the account finished the item.</param>
/// <param name="Rating">The account's star rating from 0 to 10, when set.</param>
/// <param name="LastViewedAtUnix">When the account last watched it, in seconds since 1970 UTC.</param>
public sealed record PlexWatchState(long AccountId, string ItemGuid, long ViewOffsetMs, int ViewCount, double? Rating, long? LastViewedAtUnix);

/// <summary>An intro or credits marker.</summary>
/// <param name="ItemId">The Plex item.</param>
/// <param name="Kind">The marker's text: <c>intro</c> or <c>credits</c>.</param>
/// <param name="StartMs">Where it starts.</param>
/// <param name="EndMs">Where it ends.</param>
public sealed record PlexMarker(long ItemId, string Kind, long StartMs, long EndMs);

/// <summary>A collection.</summary>
/// <param name="Name">The collection's name.</param>
/// <param name="MemberIds">The Plex items in it.</param>
/// <param name="PosterUrl">The user-chosen poster address, when there is one.</param>
public sealed record PlexCollectionGroup(string Name, IReadOnlyList<long> MemberIds, string? PosterUrl);

/// <summary>A playlist.</summary>
/// <param name="MemberIds">The Plex items in a fixed playlist; empty for a smart one.</param>
/// <param name="IsSmart">Whether Plex builds it from a query instead of a list.</param>
public sealed record PlexPlaylist(IReadOnlyList<long> MemberIds, bool IsSmart);
