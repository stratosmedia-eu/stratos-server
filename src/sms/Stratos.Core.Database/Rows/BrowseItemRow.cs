// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Items.Queries;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Database.Rows;

/// <summary>
/// One row of the item browse statement: the item, its parent and grandparent (for the series and the season
/// of an episode), the counts of what it contains, and the asking profile's state.
/// </summary>
public sealed class BrowseItemRow
{
    /// <summary>Gets or sets the identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the library.</summary>
    public Guid LibraryId { get; set; }

    /// <summary>Gets or sets the media type of the library, as stored.</summary>
    public required string MediaType { get; set; }

    /// <summary>Gets or sets the parent item.</summary>
    public Guid? ParentId { get; set; }

    /// <summary>Gets or sets the kind key.</summary>
    public required string Kind { get; set; }

    /// <summary>Gets or sets the title.</summary>
    public required string Title { get; set; }

    /// <summary>Gets or sets the sort title.</summary>
    public required string SortTitle { get; set; }

    /// <summary>Gets or sets the year.</summary>
    public int? Year { get; set; }

    /// <summary>Gets or sets the number of available files in the film.</summary>
    public int MoviePartCount { get; set; }

    /// <summary>Gets or sets the duration in milliseconds.</summary>
    public long? DurationMs { get; set; }

    /// <summary>Gets or sets the running time of the item's own file.</summary>
    public long? FileDurationMs { get; set; }

    /// <summary>Gets or sets the number among the siblings.</summary>
    public int? IndexNumber { get; set; }

    /// <summary>Gets or sets the last number of a range.</summary>
    public int? IndexNumberEnd { get; set; }

    /// <summary>Gets or sets the path below the root.</summary>
    public string? Path { get; set; }

    /// <summary>Gets or sets the identifiers at metadata providers.</summary>
    public required ExternalIds ExternalIds { get; set; }

    /// <summary>Gets or sets when the item was added.</summary>
    public DateTimeOffset DateAdded { get; set; }

    /// <summary>Gets or sets when the item changed.</summary>
    public DateTimeOffset DateModified { get; set; }

    /// <summary>Gets or sets the size of the file in bytes.</summary>
    public long? SizeBytes { get; set; }

    /// <summary>Gets or sets the kind key of the parent.</summary>
    public string? ParentKind { get; set; }

    /// <summary>Gets or sets the title of the parent.</summary>
    public string? ParentTitle { get; set; }

    /// <summary>Gets or sets the number of the parent among its siblings.</summary>
    public int? ParentIndexNumber { get; set; }

    /// <summary>Gets or sets the parent of the parent.</summary>
    public Guid? GrandparentId { get; set; }

    /// <summary>Gets or sets the title of the parent of the parent.</summary>
    public string? GrandparentTitle { get; set; }

    /// <summary>Gets or sets the number of children (series and season only).</summary>
    public long? ChildCount { get; set; }

    /// <summary>Gets or sets the number of unplayed episodes (series and season only).</summary>
    public long? UnplayedCount { get; set; }

    /// <summary>Gets or sets the profile's position.</summary>
    public long? UserPositionMs { get; set; }

    /// <summary>Gets or sets whether the profile played the item.</summary>
    public bool? UserIsPlayed { get; set; }

    /// <summary>Gets or sets the profile's number of finished plays of the item.</summary>
    public int UserPlayCount { get; set; }

    /// <summary>Gets or sets whether the profile marked the item as a favourite.</summary>
    public bool? UserIsFavorite { get; set; }

    /// <summary>Gets or sets when the profile last played the item.</summary>
    public DateTimeOffset? UserLastPlayedAt { get; set; }

    /// <summary>Gets or sets the profile's star rating of the item in half stars (1 to 10), from <c>profile_ratings</c>.</summary>
    public int? UserRatingHalves { get; set; }

    /// <summary>Builds the read model.</summary>
    /// <param name="streams">The streams of the file, when a single item is loaded.</param>
    /// <param name="certification">The certification, when a single item is loaded.</param>
    /// <param name="subtitles">The external subtitle files, when a single item is loaded (SUB-01).</param>
    /// <returns>The item.</returns>
    public BrowseItem ToItem(IEnumerable<MediaStreamRow>? streams = null, string? certification = null, IReadOnlyList<ExternalSubtitleRow>? subtitles = null)
    {
        var kind = ItemKind.Create(Kind);

        // A season sits under its series; an episode under its season, which sits under the series. An episode
        // directly under a series has no season.
        Guid? seriesId = null;
        string? seriesTitle = null;
        Guid? seasonId = null;
        string? seasonTitle = null;
        if (kind == ItemKind.Season)
        {
            (seriesId, seriesTitle) = (ParentId, ParentTitle);
        }
        else if (kind == ItemKind.Episode && ParentKind == ItemKind.Season.Value)
        {
            (seasonId, seasonTitle) = (ParentId, ParentTitle);
            (seriesId, seriesTitle) = (GrandparentId, GrandparentTitle);
        }
        else if (kind == ItemKind.Episode)
        {
            (seriesId, seriesTitle) = (ParentId, ParentTitle);
        }

        var extension = Path is null ? null : System.IO.Path.GetExtension(Path).TrimStart('.').ToLowerInvariant();
        return new BrowseItem
        {
            Id = Id,
            LibraryId = LibraryId,
            MediaType = EnumText.Parse<MediaType>(MediaType),
            Kind = kind,
            Title = Title,
            SortTitle = SortTitle,
            ParentId = ParentId,
            Year = Year,
            DurationMs = DurationMs,
            FileDurationMs = FileDurationMs,
            MoviePartCount = MoviePartCount,
            IndexNumber = IndexNumber,
            IndexNumberEnd = IndexNumberEnd,
            ParentIndexNumber = ParentIndexNumber,
            SeriesId = seriesId,
            SeriesTitle = seriesTitle,
            SeasonId = seasonId,
            SeasonTitle = seasonTitle,
            Container = string.IsNullOrEmpty(extension) ? null : extension,
            SizeBytes = SizeBytes,
            ExternalIds = ExternalIds.Values,
            DateAdded = DateAdded,
            DateModified = DateModified,
            ChildCount = ChildCount is { } children ? checked((int)children) : null,
            UnplayedCount = UnplayedCount is { } unplayed ? checked((int)unplayed) : null,
            UserPositionMs = UserPositionMs,
            UserIsPlayed = UserIsPlayed ?? false,
            UserPlayCount = UserPlayCount,
            UserIsFavorite = UserIsFavorite ?? false,
            UserLastPlayedAt = UserLastPlayedAt,
            UserRatingHalves = UserRatingHalves,
            Certification = certification,
            Streams = streams is null ? [] : ExternalSubtitleRow.Merge(streams, subtitles),
        };
    }
}

/// <summary>One row of a library view statement.</summary>
public sealed class BrowseViewRow
{
    /// <summary>Gets or sets the library.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public required string Name { get; set; }

    /// <summary>Gets or sets when the library was created.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Gets or sets the library content as stored (<see cref="EnumText"/>).</summary>
    public string Content { get; set; } = "films";

    /// <summary>Gets or sets the media type of the library, as stored.</summary>
    public required string MediaType { get; set; }

    /// <summary>Gets or sets whether the library holds a movie.</summary>
    public bool HasMovies { get; set; }

    /// <summary>Gets or sets whether the library holds a series.</summary>
    public bool HasSeries { get; set; }

    /// <summary>Builds the read model.</summary>
    /// <returns>The view.</returns>
    public BrowseView ToView()
    {
        var mediaType = EnumText.Parse<MediaType>(MediaType);
        var content = mediaType == Stratos.Sdk.MediaType.Video ? EnumText.Parse<LibraryContent>(Content) : (LibraryContent?)null;
        return new BrowseView(Id, Name, CreatedAt, HasMovies, HasSeries, content) { MediaType = mediaType };
    }
}
