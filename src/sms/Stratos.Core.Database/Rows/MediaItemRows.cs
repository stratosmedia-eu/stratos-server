// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Subtitles;
using Stratos.Sdk;
using Stratos.Sdk.Playback;

namespace Stratos.Core.Database.Rows;

/// <summary>A row of <c>media_items</c>. See <see cref="LibraryRow"/> for why rows are shared.</summary>
public sealed class MediaItemRow
{
    /// <summary>Gets or sets the item identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the identifier of the library the item belongs to.</summary>
    public Guid LibraryId { get; set; }

    /// <summary>Gets or sets the identifier of the parent item.</summary>
    public Guid? ParentId { get; set; }

    /// <summary>Gets or sets the item kind key.</summary>
    public required string Kind { get; set; }

    /// <summary>Gets or sets the title.</summary>
    public required string Title { get; set; }

    /// <summary>Gets or sets the sort title.</summary>
    public required string SortTitle { get; set; }

    /// <summary>Gets or sets the release year.</summary>
    public int? Year { get; set; }

    /// <summary>Gets or sets the identifier of the root the item lies in.</summary>
    public Guid? RootId { get; set; }

    /// <summary>Gets or sets the path relative to the root.</summary>
    public string? Path { get; set; }

    /// <summary>Gets or sets the duration in milliseconds.</summary>
    public long? DurationMs { get; set; }

    /// <summary>Gets or sets the number among the siblings.</summary>
    public int? IndexNumber { get; set; }

    /// <summary>Gets or sets the last number of a range.</summary>
    public int? IndexNumberEnd { get; set; }

    /// <summary>Gets or sets the identifiers at metadata providers.</summary>
    public required ExternalIds ExternalIds { get; set; }

    /// <summary>Gets or sets the release date of a film.</summary>
    public DateOnly? ReleaseDate { get; set; }

    /// <summary>Gets or sets the first air date of a series.</summary>
    public DateOnly? FirstAirDate { get; set; }

    /// <summary>Gets or sets the last air date of a series.</summary>
    public DateOnly? LastAirDate { get; set; }

    /// <summary>Gets or sets the air date of an episode.</summary>
    public DateOnly? EpisodeAirDate { get; set; }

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

    /// <summary>Gets or sets when the item was added.</summary>
    public DateTimeOffset DateAdded { get; set; }

    /// <summary>Gets or sets when the item was last changed.</summary>
    public DateTimeOffset DateModified { get; set; }

    /// <summary>Describes an item for a write statement.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The row.</returns>
    public static MediaItemRow From(MediaItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new()
        {
            Id = item.Id,
            LibraryId = item.LibraryId,
            ParentId = item.ParentId,
            Kind = item.Kind.Value,
            Title = item.Title,
            SortTitle = item.SortTitle,
            Year = item.Year,
            RootId = item.RootId,
            Path = item.Path,
            DurationMs = item.DurationMs,
            IndexNumber = item.IndexNumber,
            IndexNumberEnd = item.IndexNumberEnd,
            ExternalIds = item.ExternalIds,
            ReleaseDate = item.ReleaseDate,
            FirstAirDate = item.FirstAirDate,
            LastAirDate = item.LastAirDate,
            EpisodeAirDate = item.EpisodeAirDate,
            SeriesStatus = item.SeriesStatus,
            OriginalLanguage = item.OriginalLanguage,
            Edition = item.Edition,
            Popularity = item.Popularity,
            VoteCount = item.VoteCount,
            DateAdded = item.DateAdded,
            DateModified = item.DateModified,
        };
    }

    /// <summary>Rebuilds the item. A row that breaks a rule is corrupt data, so this throws.</summary>
    /// <param name="ratings">The rows of the item's content ratings.</param>
    /// <param name="companies">The rows of the item's studios and networks.</param>
    /// <param name="productionCountries">The item's production countries.</param>
    /// <param name="keywords">The item's keywords.</param>
    /// <returns>The item.</returns>
    public MediaItem ToEntity(
        IEnumerable<ContentRatingRow> ratings,
        IEnumerable<ItemCompanyRow> companies,
        IEnumerable<string> productionCountries,
        IEnumerable<string> keywords)
    {
        ArgumentNullException.ThrowIfNull(ratings);
        ArgumentNullException.ThrowIfNull(companies);
        ArgumentNullException.ThrowIfNull(productionCountries);
        ArgumentNullException.ThrowIfNull(keywords);
        var companyRows = companies.ToArray();
        var details = MediaItemDetails.Create(
            ReleaseDate,
            FirstAirDate,
            LastAirDate,
            SeriesStatus,
            OriginalLanguage,
            Edition,
            Popularity,
            VoteCount,
            productionCountries,
            companyRows.Where(company => company.Kind == "studio").OrderBy(company => company.Position).Select(company => company.Name),
            companyRows.Where(company => company.Kind == "network").OrderBy(company => company.Position).Select(company => company.Name),
            keywords,
            EpisodeAirDate).Value;
        return MediaItem.Create(
            Id,
            LibraryId,
            ItemKind.Create(Kind),
            Title,
            DateAdded,
            ParentId,
            SortTitle,
            Year,
            RootId,
            Path,
            DurationMs,
            ExternalIds,
            ratings.Select(rating => rating.ToEntity()),
            DateModified,
            IndexNumber,
            IndexNumberEnd,
            details).Value;
    }
}

/// <summary>A row of <c>media_item_companies</c>: a studio or a network of an item.</summary>
public sealed class ItemCompanyRow
{
    /// <summary>Gets or sets the identifier of the item.</summary>
    public Guid MediaItemId { get; set; }

    /// <summary>Gets or sets the kind as stored: <c>studio</c> or <c>network</c>.</summary>
    public required string Kind { get; set; }

    /// <summary>Gets or sets the position in the provider's list.</summary>
    public int Position { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public required string Name { get; set; }
}

/// <summary>A row of <c>media_item_ratings</c>.</summary>
public sealed class ContentRatingRow
{
    /// <summary>Gets or sets the identifier of the item.</summary>
    public Guid MediaItemId { get; set; }

    /// <summary>Gets or sets the country code.</summary>
    public required string Country { get; set; }

    /// <summary>Gets or sets the certification as the country writes it.</summary>
    public required string Certification { get; set; }

    /// <summary>Gets or sets the minimum age the certification stands for.</summary>
    public int? MinAge { get; set; }

    /// <summary>Describes a rating for a write statement.</summary>
    /// <param name="mediaItemId">The identifier of the item.</param>
    /// <param name="rating">The rating.</param>
    /// <returns>The row.</returns>
    public static ContentRatingRow From(Guid mediaItemId, ContentRating rating)
    {
        ArgumentNullException.ThrowIfNull(rating);
        return new() { MediaItemId = mediaItemId, Country = rating.Country, Certification = rating.Certification, MinAge = rating.MinimumAge };
    }

    /// <summary>Rebuilds the rating. A row that breaks a rule is corrupt data, so this throws.</summary>
    /// <returns>The rating.</returns>
    public ContentRating ToEntity() => ContentRating.Create(Country, Certification, MinAge).Value;
}

/// <summary>A row of <c>media_streams</c>.</summary>
public sealed class MediaStreamRow
{
    /// <summary>Gets or sets the identifier of the item.</summary>
    public Guid MediaItemId { get; set; }

    /// <summary>Gets or sets the position of the stream in the file.</summary>
    public int StreamIndex { get; set; }

    /// <summary>Gets or sets the stream kind as stored (<see cref="EnumText"/>).</summary>
    public required string Kind { get; set; }

    /// <summary>Gets or sets the codec name.</summary>
    public required string Codec { get; set; }

    /// <summary>Gets or sets the codec profile.</summary>
    public string? Profile { get; set; }

    /// <summary>Gets or sets the codec level.</summary>
    public int? Level { get; set; }

    /// <summary>Gets or sets the bit rate in bits per second.</summary>
    public long? Bitrate { get; set; }

    /// <summary>Gets or sets the language as the file names it (lower case).</summary>
    public string? Language { get; set; }

    /// <summary>Gets or sets the title.</summary>
    public string? Title { get; set; }

    /// <summary>Gets or sets a value indicating whether the stream is the default of its kind.</summary>
    public bool IsDefault { get; set; }

    /// <summary>Gets or sets a value indicating whether the stream is a forced subtitle.</summary>
    public bool IsForced { get; set; }

    /// <summary>Gets or sets the width in pixels.</summary>
    public int? Width { get; set; }

    /// <summary>Gets or sets the height in pixels.</summary>
    public int? Height { get; set; }

    /// <summary>Gets or sets the frame rate.</summary>
    public double? FrameRate { get; set; }

    /// <summary>Gets or sets the bit depth.</summary>
    public int? BitDepth { get; set; }

    /// <summary>Gets or sets the HDR format as stored (<see cref="EnumText"/>).</summary>
    public string? Hdr { get; set; }

    /// <summary>Gets or sets the number of audio channels.</summary>
    public int? Channels { get; set; }

    /// <summary>Gets or sets the sample rate in hertz.</summary>
    public int? SampleRate { get; set; }

    /// <summary>Gets or sets the colour primaries (video).</summary>
    public string? ColorPrimaries { get; set; }

    /// <summary>Gets or sets the transfer characteristics (video).</summary>
    public string? ColorTransfer { get; set; }

    /// <summary>Gets or sets the colour matrix (video).</summary>
    public string? ColorMatrix { get; set; }

    /// <summary>Gets or sets the colour range, <c>limited</c> or <c>full</c> (video).</summary>
    public string? ColorRange { get; set; }

    /// <summary>Gets or sets the chroma subsampling (video).</summary>
    public string? ChromaSubsampling { get; set; }

    /// <summary>Gets or sets the codec tag, such as <c>hvc1</c> (video).</summary>
    public string? CodecTag { get; set; }

    /// <summary>Gets or sets the number of reference frames (video).</summary>
    public int? ReferenceFrames { get; set; }

    /// <summary>Gets or sets the channel layout (audio).</summary>
    public string? ChannelLayout { get; set; }

    /// <summary>Gets or sets the language as a BCP-47 tag.</summary>
    public string? LanguageTag { get; set; }

    /// <summary>Describes a stream for a write statement.</summary>
    /// <param name="mediaItemId">The identifier of the item.</param>
    /// <param name="stream">The stream.</param>
    /// <returns>The row.</returns>
    public static MediaStreamRow From(Guid mediaItemId, MediaStream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return new()
        {
            MediaItemId = mediaItemId,
            StreamIndex = stream.Index,
            Kind = EnumText.ToText(stream.Kind),
            Codec = stream.Codec,
            Profile = stream.Profile,
            Level = stream.Level,
            Bitrate = stream.Bitrate,
            Language = stream.Language,
            Title = stream.Title,
            IsDefault = stream.IsDefault,
            IsForced = stream.IsForced,
            Width = stream.Width,
            Height = stream.Height,
            FrameRate = stream.FrameRate,
            BitDepth = stream.BitDepth,
            Hdr = stream.Hdr is { } hdr ? EnumText.ToText(hdr) : null,
            Channels = stream.Channels,
            SampleRate = stream.SampleRate,
            ColorPrimaries = stream.ColorPrimaries,
            ColorTransfer = stream.ColorTransfer,
            ColorMatrix = stream.ColorMatrix,
            ColorRange = stream.ColorRange,
            ChromaSubsampling = stream.ChromaSubsampling,
            CodecTag = stream.CodecTag,
            ReferenceFrames = stream.ReferenceFrames,
            ChannelLayout = stream.ChannelLayout,
            LanguageTag = stream.LanguageTag,
        };
    }

    /// <summary>Rebuilds the stream. A row that breaks a rule is corrupt data, so this throws.</summary>
    /// <returns>The stream.</returns>
    public MediaStream ToEntity() => MediaStream.Create(
        StreamIndex,
        EnumText.Parse<MediaStreamKind>(Kind),
        Codec,
        Profile,
        Level,
        Bitrate,
        Language,
        Title,
        IsDefault,
        IsForced,
        Width,
        Height,
        FrameRate,
        BitDepth,
        Hdr is null ? null : EnumText.Parse<HdrFormat>(Hdr),
        Channels,
        SampleRate,
        ColorPrimaries,
        ColorTransfer,
        ColorMatrix,
        ColorRange,
        ChromaSubsampling,
        CodecTag,
        ReferenceFrames,
        ChannelLayout).Value;

    /// <summary>Builds the read model of the stream. Every stored stream is in the file itself, so none is external.</summary>
    /// <returns>The read model.</returns>
    public MediaStreamDto ToDto() => new()
    {
        Index = StreamIndex,
        Kind = EnumText.Parse<MediaStreamKind>(Kind),
        Codec = Codec,
        Profile = Profile,
        Level = Level,
        Bitrate = Bitrate,
        Language = Language,
        LanguageTag = LanguageTag,
        Title = Title,
        IsDefault = IsDefault,
        IsForced = IsForced,
        IsExternal = false,
        NeedsBurnIn = EnumText.Parse<MediaStreamKind>(Kind) == MediaStreamKind.Subtitle && SubtitleCodecs.IsImage(Codec),
        Width = Width,
        Height = Height,
        FrameRate = FrameRate,
        BitDepth = BitDepth,
        Hdr = Hdr is null ? null : EnumText.Parse<HdrFormat>(Hdr),
        Channels = Channels,
        SampleRate = SampleRate,
        ColorPrimaries = ColorPrimaries,
        ColorTransfer = ColorTransfer,
        ColorMatrix = ColorMatrix,
        ColorRange = ColorRange,
        ChromaSubsampling = ChromaSubsampling,
        CodecTag = CodecTag,
        ReferenceFrames = ReferenceFrames,
        ChannelLayout = ChannelLayout,
    };
}
