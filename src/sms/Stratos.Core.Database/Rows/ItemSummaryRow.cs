// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Sdk;
using Stratos.Sdk.Items;
using Stratos.Sdk.Playback;
using Stratos.Sdk.Progress;

namespace Stratos.Core.Database.Rows;

/// <summary>
/// What the item queries read for one item: the item's own columns, the media type of its library, and the
/// asking profile's playback state. It is a read model row, not an entity (code-style.md, light CQRS).
/// </summary>
public sealed class ItemSummaryRow
{
    /// <summary>Gets or sets the item identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the identifier of the library the item belongs to.</summary>
    public Guid LibraryId { get; set; }

    /// <summary>Gets or sets the media type of the library, as stored (<see cref="EnumText"/>).</summary>
    public required string MediaType { get; set; }

    /// <summary>Gets or sets the identifier of the parent item.</summary>
    public Guid? ParentId { get; set; }

    /// <summary>Gets or sets the item kind key.</summary>
    public required string Kind { get; set; }

    /// <summary>Gets or sets the title.</summary>
    public required string Title { get; set; }

    /// <summary>Gets or sets the release year.</summary>
    public int? Year { get; set; }

    /// <summary>Gets or sets the duration in milliseconds.</summary>
    public long? DurationMs { get; set; }

    /// <summary>Gets or sets the identifiers at metadata providers.</summary>
    public required ExternalIds ExternalIds { get; set; }

    /// <summary>Gets or sets when the item was added.</summary>
    public DateTimeOffset DateAdded { get; set; }

    /// <summary>Gets or sets the profile's resume position, or <c>null</c> when it has no state for the item.</summary>
    public long? UserPositionMs { get; set; }

    /// <summary>Gets or sets whether the profile has played the item, or <c>null</c> when it has no state for the item.</summary>
    public bool? UserIsPlayed { get; set; }

    /// <summary>Gets or sets when the profile last played the item.</summary>
    public DateTimeOffset? UserLastPlayedAt { get; set; }

    /// <summary>Gets or sets since when the item's root is offline (NSRC-05), or <c>null</c> when it is not, or the item has no root.</summary>
    public DateTimeOffset? RootOfflineSince { get; set; }

    /// <summary>Gets or sets the release date of a film (VID-08.1), when the detail query reads it.</summary>
    public DateOnly? ReleaseDate { get; set; }

    /// <summary>Gets or sets the first air date of a series.</summary>
    public DateOnly? FirstAirDate { get; set; }

    /// <summary>Gets or sets the last air date of a series.</summary>
    public DateOnly? LastAirDate { get; set; }

    /// <summary>Gets or sets the series status as stored.</summary>
    public string? SeriesStatus { get; set; }

    /// <summary>Gets or sets the original language.</summary>
    public string? OriginalLanguage { get; set; }

    /// <summary>Gets or sets the edition label.</summary>
    public string? Edition { get; set; }

    /// <summary>Gets or sets the popularity score.</summary>
    public double? Popularity { get; set; }

    /// <summary>Gets or sets the number of votes.</summary>
    public int? VoteCount { get; set; }

    /// <summary>Builds the summary read model.</summary>
    /// <returns>The summary.</returns>
    public MediaItemSummaryDto ToSummaryDto() => new()
    {
        Id = Id,
        LibraryId = LibraryId,
        MediaType = EnumText.Parse<MediaType>(MediaType),
        Kind = ItemKind.Create(Kind),
        Title = Title,
        DateAdded = DateAdded,
        ExternalIds = new ExternalIdsDto(ExternalIds.Values),
        ParentId = ParentId,
        Year = Year,
        DurationMs = DurationMs,
        UserData = GetUserData(),
        Unavailable = RootOfflineSince is null ? null : true,
    };

    /// <summary>Builds the detail read model.</summary>
    /// <param name="streams">The rows of the item's streams.</param>
    /// <param name="rating">The certification that applies to the asking profile, or <c>null</c> when the item has none.</param>
    /// <param name="childCount">How many items below this one the profile may see.</param>
    /// <param name="subtitles">The external subtitle files of the item, ordered by path (SUB-01).</param>
    /// <param name="companies">The studios and networks of the item (VID-08.1).</param>
    /// <param name="productionCountries">The production countries of the item (VID-08.1).</param>
    /// <param name="keywords">The keywords of the item (VID-08.1).</param>
    /// <returns>The detail.</returns>
    public MediaItemDetailDto ToDetailDto(
        IEnumerable<MediaStreamRow> streams,
        ContentRatingRow? rating,
        int childCount,
        IReadOnlyList<ExternalSubtitleRow>? subtitles = null,
        IEnumerable<ItemCompanyRow>? companies = null,
        IEnumerable<string>? productionCountries = null,
        IEnumerable<string>? keywords = null)
    {
        ArgumentNullException.ThrowIfNull(streams);
        var merged = ExternalSubtitleRow.Merge(streams, subtitles);
        return new()
        {
            Id = Id,
            LibraryId = LibraryId,
            MediaType = EnumText.Parse<MediaType>(MediaType),
            Kind = ItemKind.Create(Kind),
            Title = Title,
            DateAdded = DateAdded,
            ExternalIds = new ExternalIdsDto(ExternalIds.Values),
            ParentId = ParentId,
            Year = Year,
            DurationMs = DurationMs,
            UserData = GetUserData(),
            Unavailable = RootOfflineSince is null ? null : true,
            Certification = rating?.Certification,
            MinimumAge = rating?.MinAge,
            ChildCount = childCount,
            Streams = merged,
            Versions = TrackSummaries(merged, Edition),
            ReleaseDate = ReleaseDate,
            FirstAirDate = FirstAirDate,
            LastAirDate = LastAirDate,
            SeriesStatus = SeriesStatus,
            OriginalLanguage = OriginalLanguage,
            Edition = Edition,
            Popularity = Popularity,
            VoteCount = VoteCount,
            ProductionCountries = OrNull([.. (productionCountries ?? []).OrderBy(country => country, StringComparer.Ordinal)]),
            Studios = OrNull(Companies(companies, "studio")),
            Networks = OrNull(Companies(companies, "network")),
            Keywords = OrNull([.. (keywords ?? []).OrderBy(keyword => keyword, StringComparer.Ordinal)]),
        };
    }

    private static MediaVersionSummaryDto[]? TrackSummaries(IReadOnlyList<MediaStreamDto> streams, string? name)
    {
        if (streams.Count == 0)
        {
            return null;
        }

        return
        [
            new()
            {
                Name = name,
                AudioTracks = [.. streams.Where(s => s.Kind == MediaStreamKind.Audio).Select(Track)],
                SubtitleTracks = [.. streams.Where(s => s.Kind == MediaStreamKind.Subtitle).Select(Track)],
            },
        ];
    }

    private static TrackSummaryDto Track(MediaStreamDto stream) => new()
    {
        Index = stream.Index,
        Language = stream.LanguageTag ?? stream.Language,
        Codec = stream.Codec,
        Title = stream.Title,
        Channels = stream.Channels,
        IsDefault = stream.IsDefault,
        IsForced = stream.IsForced,
        IsExternal = stream.IsExternal,
    };

    private static string[]? OrNull(string[] values) => values.Length > 0 ? values : null;

    private static string[] Companies(IEnumerable<ItemCompanyRow>? companies, string kind) =>
        [.. (companies ?? []).Where(company => company.Kind == kind).OrderBy(company => company.Position).Select(company => company.Name)];

    private UserItemDataDto? GetUserData() =>
        UserPositionMs is { } position ? new(position, UserIsPlayed ?? false, UserLastPlayedAt) : null;
}
