// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, only the fields the browsing clients read (JFC-R4), images only as tags and BlurHashes, no path, the server id as text, 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Model/Dto/BaseItemDto.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>An item as Jellyfin clients read it: a movie, a series, a season, an episode, or a library view.</summary>
/// <param name="Id">The id, 32 hex digits without dashes in JSON.</param>
/// <param name="Name">The title.</param>
/// <param name="ServerId">The id of the server.</param>
/// <param name="Type">The item type: "Movie", "Series", "Season", "Episode" or "CollectionFolder".</param>
internal sealed record BaseItemDto(Guid Id, string Name, string ServerId, string Type)
{
    /// <summary>Gets the type of media; "Video" or "Unknown" for a folder.</summary>
    public string MediaType { get; init; } = "Unknown";

    /// <summary>Gets the title items are sorted by.</summary>
    public string? SortName { get; init; }

    /// <summary>Gets the original title from the item's texts when the client asks for it.</summary>
    public string? OriginalTitle { get; init; }

    /// <summary>Gets the kind of content of a library view ("movies", "tvshows"); none for a mixed library.</summary>
    public string? CollectionType { get; init; }

    /// <summary>Gets a value indicating whether the item holds other items.</summary>
    public bool IsFolder { get; init; }

    /// <summary>Gets the parent: a season's series, an episode's season, an item's library.</summary>
    public Guid? ParentId { get; init; }

    /// <summary>Gets the id the Android TV app keys its display preferences by; never missing on a folder.</summary>
    public string? DisplayPreferencesId { get; init; }

    /// <summary>Gets the number of children.</summary>
    public int? ChildCount { get; init; }

    /// <summary>Gets the total number of files when the film is split into parts.</summary>
    public int? PartCount { get; init; }

    /// <summary>Gets the duration in ticks.</summary>
    public long? RunTimeTicks { get; init; }

    /// <summary>Gets the year of production.</summary>
    public int? ProductionYear { get; init; }

    /// <summary>Gets the number among the siblings (episode number, season number).</summary>
    public int? IndexNumber { get; init; }

    /// <summary>Gets the last episode number of a file holding a range.</summary>
    public int? IndexNumberEnd { get; init; }

    /// <summary>Gets the number of the parent (the season number of an episode).</summary>
    public int? ParentIndexNumber { get; init; }

    /// <summary>Gets the name of the series.</summary>
    public string? SeriesName { get; init; }

    /// <summary>Gets the id of the series.</summary>
    public Guid? SeriesId { get; init; }

    /// <summary>Gets the id of the season.</summary>
    public Guid? SeasonId { get; init; }

    /// <summary>Gets the name of the season.</summary>
    public string? SeasonName { get; init; }

    /// <summary>Gets when the item was added.</summary>
    public DateTimeOffset? DateCreated { get; init; }

    /// <summary>Gets the plot summary (CAPI-11); on lists only when <c>Fields</c> asks for <c>Overview</c>, always on an item's own page.</summary>
    public string? Overview { get; init; }

    /// <summary>Gets the taglines (zero or one); same rule as <see cref="Overview"/>.</summary>
    public IReadOnlyList<string>? Taglines { get; init; }

    /// <summary>Gets the community rating from 0 to 10; same rule as <see cref="Overview"/>.</summary>
    public float? CommunityRating { get; init; }

    /// <summary>Gets the certification.</summary>
    public string? OfficialRating { get; init; }

    /// <summary>Gets the identifiers at metadata providers, with the names Jellyfin uses ("Tmdb", "Imdb").</summary>
    public IReadOnlyDictionary<string, string>? ProviderIds { get; init; }

    /// <summary>Gets where the item is kept; "FileSystem" for an item with a file.</summary>
    public string? LocationType { get; init; }

    /// <summary>Gets the container of the item's file.</summary>
    public string? Container { get; init; }

    /// <summary>Gets the state of the signed-in user.</summary>
    public UserItemDataDto? UserData { get; init; }

    /// <summary>Gets the playable files; at least one for a movie or an episode on a detail page.</summary>
    public IReadOnlyList<MediaSourceInfo>? MediaSources { get; init; }

    /// <summary>Gets the number of playable files.</summary>
    public int? MediaSourceCount { get; init; }

    /// <summary>Gets the streams of the first file.</summary>
    public IReadOnlyList<MediaStream>? MediaStreams { get; init; }

    /// <summary>Gets the genres; empty until metadata fills them.</summary>
    public IReadOnlyList<string>? Genres { get; init; }

    /// <summary>Gets the studios; empty until metadata fills them.</summary>
    public IReadOnlyList<string>? Studios { get; init; }

    /// <summary>Gets the people; empty until metadata fills them.</summary>
    public IReadOnlyList<BaseItemPersonDto>? People { get; init; }

    /// <summary>Gets the scrub-preview sprites (Jellyfin 10.9 and later): media source id → thumbnail width → info. Only on an item's own page, and only when the sprites exist.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<int, TrickplayInfoDto>>? Trickplay { get; init; }

    /// <summary>Gets the chapters; empty until the probe fills them.</summary>
    public IReadOnlyList<string>? Chapters { get; init; }

    /// <summary>Gets the image tags by type ("Primary", "Thumb", "Logo"). Always present, as on a Jellyfin server; empty without images.</summary>
    public IReadOnlyDictionary<string, string> ImageTags { get; init; } = new Dictionary<string, string>();

    /// <summary>Gets the backdrop image tags, in the order of the backdrop index; empty without backdrops.</summary>
    public IReadOnlyList<string> BackdropImageTags { get; init; } = [];

    /// <summary>Gets the BlurHashes by image type, each by the tag of its image: <c>{"Primary": {"tag": "hash"}}</c>. Always present.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> ImageBlurHashes { get; init; } = new Dictionary<string, IReadOnlyDictionary<string, string>>();

    /// <summary>Gets the width divided by the height of the primary image.</summary>
    public double? PrimaryImageAspectRatio { get; init; }

    /// <summary>Gets the tag of the primary image of the series, for a season or an episode.</summary>
    public string? SeriesPrimaryImageTag { get; init; }

    /// <summary>Gets the item whose backdrops a season or an episode shows (its series).</summary>
    public Guid? ParentBackdropItemId { get; init; }

    /// <summary>Gets the backdrop tags of <see cref="ParentBackdropItemId"/>.</summary>
    public IReadOnlyList<string>? ParentBackdropImageTags { get; init; }
}
