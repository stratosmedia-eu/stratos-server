// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Sdk;

namespace Stratos.Core.Items;

/// <summary>
/// Anything in a library: a movie, series, season, episode, album, track, book, issue…
/// Its <see cref="Kind"/> says which. An aggregate of its own; it refers to its library, root, and parent by ID.
/// </summary>
/// <remarks>
/// <para>
/// This is the part every media type shares. What only one media type needs lives in that plugin's
/// own model and tables.
/// </para>
/// <para>
/// Immutable. <see cref="Create"/> is the only way to get an instance, so an item always satisfies
/// its rules; a change creates a new instance with the same <see cref="Entity.Id"/>.
/// </para>
/// </remarks>
public sealed class MediaItem : Entity
{
    /// <summary>The largest number of characters in a title or sort title.</summary>
    public const int MaxTitleLength = 500;

    /// <summary>The largest number of characters in a path.</summary>
    public const int MaxPathLength = 4096;

    private MediaItem(Guid id, Guid libraryId, ItemKind kind, string title, string sortTitle, DateTimeOffset dateAdded, DateTimeOffset dateModified)
        : base(id)
    {
        LibraryId = libraryId;
        Kind = kind;
        Title = title;
        SortTitle = sortTitle;
        DateAdded = dateAdded;
        DateModified = dateModified;
    }

    /// <summary>Gets the identifier of the library the item belongs to.</summary>
    public Guid LibraryId { get; }

    /// <summary>Gets the identifier of the item one level up (the season of an episode), or <c>null</c> at the top level.</summary>
    public Guid? ParentId { get; private init; }

    /// <summary>Gets what the item is. Never <see cref="ItemKind.Unknown"/>.</summary>
    public ItemKind Kind { get; }

    /// <summary>Gets the display title.</summary>
    public string Title { get; }

    /// <summary>Gets the title used for sorting. The same as <see cref="Title"/> unless one was given.</summary>
    public string SortTitle { get; }

    /// <summary>Gets the release year, or <c>null</c> when unknown.</summary>
    public int? Year { get; private init; }

    /// <summary>
    /// Gets the identifier of the library root that holds the item's file or folder, or <c>null</c>
    /// for an item without one. Set exactly when <see cref="Path"/> is set.
    /// </summary>
    public Guid? RootId { get; private init; }

    /// <summary>
    /// Gets the path of the item's file or folder, relative to its root, with <c>/</c> between
    /// segments (<c>Show/Season 01/S01E01.mkv</c>). <c>null</c> for an item without one.
    /// </summary>
    /// <remarks>
    /// Never absolute and never with <c>.</c> or <c>..</c> segments, so it cannot point outside its
    /// root (security.md). Only a storage provider turns it into something that can be opened (DECISIONS.md D-11).
    /// </remarks>
    public string? Path { get; private init; }

    /// <summary>Gets the running time in milliseconds, or <c>null</c> for an item without one.</summary>
    public long? DurationMs { get; private init; }

    /// <summary>
    /// Gets the item's number among its siblings (episode in a season, season in a series), or <c>null</c> when it has none.
    /// Zero is allowed: season 0 holds the specials.
    /// </summary>
    public int? IndexNumber { get; private init; }

    /// <summary>Gets the last number when one file holds a range (episodes 1 to 2), or <c>null</c>. Never below <see cref="IndexNumber"/>.</summary>
    public int? IndexNumberEnd { get; private init; }

    /// <summary>Gets the identifiers of the item at outside services.</summary>
    public ExternalIds ExternalIds { get; private init; } = ExternalIds.Empty;

    /// <summary>Gets the content ratings of the item, at most one per country.</summary>
    public IReadOnlyList<ContentRating> Ratings { get; private init; } = [];

    /// <summary>Gets the details the metadata providers and the owner gave the item (VID-08.1). Read through the members below.</summary>
    private MediaItemDetails Details { get; init; } = MediaItemDetails.Empty;

    /// <summary>Gets the release date of a film, or <c>null</c>.</summary>
    public DateOnly? ReleaseDate => Details.ReleaseDate;

    /// <summary>Gets the first air date of a series, or <c>null</c>.</summary>
    public DateOnly? FirstAirDate => Details.FirstAirDate;

    /// <summary>Gets the last air date of a series, or <c>null</c>.</summary>
    public DateOnly? LastAirDate => Details.LastAirDate;

    /// <summary>Gets the air date of an episode, or <c>null</c>.</summary>
    public DateOnly? EpisodeAirDate => Details.EpisodeAirDate;

    /// <summary>Gets the series status, <c>continuing</c> or <c>ended</c>, or <c>null</c>.</summary>
    public string? SeriesStatus => Details.SeriesStatus;

    /// <summary>Gets the original language as a lower-case ISO 639 code, or <c>null</c>.</summary>
    public string? OriginalLanguage => Details.OriginalLanguage;

    /// <summary>Gets the label of a version, such as <c>Director's Cut</c>, or <c>null</c>.</summary>
    public string? Edition => Details.Edition;

    /// <summary>Gets the provider's popularity score, or <c>null</c>.</summary>
    public double? Popularity => Details.Popularity;

    /// <summary>Gets the number of votes behind the community rating, or <c>null</c>.</summary>
    public int? VoteCount => Details.VoteCount;

    /// <summary>Gets the ISO 3166-1 codes of the production countries.</summary>
    public IReadOnlyList<string> ProductionCountries => Details.ProductionCountries;

    /// <summary>Gets the studios of a film, in the provider's order.</summary>
    public IReadOnlyList<string> Studios => Details.Studios;

    /// <summary>Gets the networks of a series, in the provider's order.</summary>
    public IReadOnlyList<string> Networks => Details.Networks;

    /// <summary>Gets the provider's keywords (not the owner's labels).</summary>
    public IReadOnlyList<string> Keywords => Details.Keywords;

    /// <summary>Gets when the item first entered the library, in UTC.</summary>
    public DateTimeOffset DateAdded { get; }

    /// <summary>
    /// Gets when the item's record last changed on this server (new metadata, a changed file), in UTC.
    /// Not the file's own modification time.
    /// </summary>
    public DateTimeOffset DateModified { get; }

    /// <summary>Returns a copy of this item with another running time, as the probe found it.</summary>
    /// <param name="durationMs">The running time in milliseconds.</param>
    /// <returns>The changed item, or <see cref="MediaItemErrors.DurationInvalid"/> when <paramref name="durationMs"/> is negative.</returns>
    /// <remarks>The record's <see cref="DateModified"/> stays: the file was not edited, only measured.</remarks>
    public Result<MediaItem> WithDuration(long durationMs) => durationMs < 0
        ? MediaItemErrors.DurationInvalid
        : new MediaItem(Id, LibraryId, Kind, Title, SortTitle, DateAdded, DateModified)
        {
            ParentId = ParentId,
            Year = Year,
            RootId = RootId,
            Path = Path,
            DurationMs = durationMs,
            IndexNumber = IndexNumber,
            IndexNumberEnd = IndexNumberEnd,
            ExternalIds = ExternalIds,
            Ratings = Ratings,
            Details = Details,
        };

    /// <summary>Returns a copy of this item with other details (VID-08.1), as a provider refresh or the owner's edit gives them.</summary>
    /// <param name="details">The details. Replaces all of the item's details; a value that is not given stays unset.</param>
    /// <returns>The changed item.</returns>
    /// <remarks>The record's <see cref="DateModified"/> stays here: the caller that stores the change sets it.</remarks>
    public MediaItem WithDetails(MediaItemDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        return new MediaItem(Id, LibraryId, Kind, Title, SortTitle, DateAdded, DateModified)
        {
            ParentId = ParentId,
            Year = Year,
            RootId = RootId,
            Path = Path,
            DurationMs = DurationMs,
            IndexNumber = IndexNumber,
            IndexNumberEnd = IndexNumberEnd,
            ExternalIds = ExternalIds,
            Ratings = Ratings,
            Details = details,
        };
    }

    /// <summary>Returns a copy of this item with one more identifier at an outside service (or another value for one it has).</summary>
    /// <param name="provider">The service key (<c>tmdb_collection</c>); see <see cref="Items.ExternalIds"/> for the rules.</param>
    /// <param name="value">The identifier there.</param>
    /// <returns>The changed item, or <see cref="MediaItemErrors.ExternalIdInvalid"/>.</returns>
    /// <remarks>The record's <see cref="DateModified"/> stays: the file was not edited, only described.</remarks>
    public Result<MediaItem> WithExternalId(string provider, string value)
    {
        var merged = new Dictionary<string, string>(ExternalIds.Values, StringComparer.Ordinal) { [provider ?? string.Empty] = value };
        var ids = Items.ExternalIds.Create(merged);
        return ids.IsFailure
            ? ids.Error
            : new MediaItem(Id, LibraryId, Kind, Title, SortTitle, DateAdded, DateModified)
            {
                ParentId = ParentId,
                Year = Year,
                RootId = RootId,
                Path = Path,
                DurationMs = DurationMs,
                IndexNumber = IndexNumber,
                IndexNumberEnd = IndexNumberEnd,
                ExternalIds = ids.Value,
                Ratings = Ratings,
                Details = Details,
            };
    }

    /// <summary>Creates an item, new or from stored data.</summary>
    /// <param name="id">The identifier of the item.</param>
    /// <param name="libraryId">The identifier of the library the item belongs to.</param>
    /// <param name="kind">What the item is.</param>
    /// <param name="title">The display title. Surrounding white space is removed.</param>
    /// <param name="dateAdded">When the item first entered the library.</param>
    /// <param name="parentId">The identifier of the item one level up, or <c>null</c> at the top level.</param>
    /// <param name="sortTitle">The title used for sorting. Defaults to the title.</param>
    /// <param name="year">The release year.</param>
    /// <param name="rootId">The identifier of the library root that holds the item's file or folder.</param>
    /// <param name="path">The path of the file or folder, relative to the root, with <c>/</c> between segments.</param>
    /// <param name="durationMs">The running time in milliseconds.</param>
    /// <param name="externalIds">The identifiers at outside services. Defaults to none.</param>
    /// <param name="ratings">The content ratings, at most one per country. Defaults to none.</param>
    /// <param name="dateModified">When the item's record last changed. Defaults to <paramref name="dateAdded"/>.</param>
    /// <param name="indexNumber">The number among the siblings, not negative.</param>
    /// <param name="indexNumberEnd">The last number of a range, given only with <paramref name="indexNumber"/> and not below it.</param>
    /// <param name="details">The item's details (VID-08.1). Defaults to none.</param>
    /// <returns>
    /// The item, or one of <see cref="MediaItemErrors.TitleInvalid"/>, <see cref="MediaItemErrors.SortTitleInvalid"/>,
    /// <see cref="MediaItemErrors.YearInvalid"/>, <see cref="MediaItemErrors.PathInvalid"/>,
    /// <see cref="MediaItemErrors.DurationInvalid"/>, <see cref="MediaItemErrors.IndexNumberInvalid"/>,
    /// <see cref="MediaItemErrors.RatingDuplicateCountry"/>.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// Thrown for values only the server itself supplies: an empty identifier, an item that is its own
    /// parent, the kind <see cref="ItemKind.Unknown"/>, a root without a path or a path without a root,
    /// or a <paramref name="dateModified"/> earlier than <paramref name="dateAdded"/>.
    /// </exception>
    public static Result<MediaItem> Create(
        Guid id,
        Guid libraryId,
        ItemKind kind,
        string? title,
        DateTimeOffset dateAdded,
        Guid? parentId = null,
        string? sortTitle = null,
        int? year = null,
        Guid? rootId = null,
        string? path = null,
        long? durationMs = null,
        ExternalIds? externalIds = null,
        IEnumerable<ContentRating>? ratings = null,
        DateTimeOffset? dateModified = null,
        int? indexNumber = null,
        int? indexNumberEnd = null,
        MediaItemDetails? details = null)
    {
        DomainRules.RequireId(id, nameof(id));
        DomainRules.RequireId(libraryId, nameof(libraryId));
        RequireServerSuppliedValues(id, kind, parentId, rootId, path);
        var (added, modified) = DomainRules.NormalizeTimestamps(dateAdded, dateModified, nameof(dateModified));

        var validTitle = DomainRules.NormalizeText(title, MaxTitleLength);
        if (validTitle is null)
        {
            return MediaItemErrors.TitleInvalid;
        }

        var validSortTitle = sortTitle is null ? validTitle : DomainRules.NormalizeText(sortTitle, MaxTitleLength);
        if (validSortTitle is null)
        {
            return MediaItemErrors.SortTitleInvalid;
        }

        if (year is < 1 or > 9999)
        {
            return MediaItemErrors.YearInvalid;
        }

        if (path is not null && !IsCleanRelativePath(path))
        {
            return MediaItemErrors.PathInvalid;
        }

        if (durationMs < 0)
        {
            return MediaItemErrors.DurationInvalid;
        }

        if (indexNumber < 0 || (indexNumberEnd is { } end && (indexNumber is null || end < indexNumber)))
        {
            return MediaItemErrors.IndexNumberInvalid;
        }

        ContentRating[] ratingList = [.. ratings ?? []];
        if (ratingList.Select(rating => rating.Country).Distinct(StringComparer.Ordinal).Count() != ratingList.Length)
        {
            return MediaItemErrors.RatingDuplicateCountry;
        }

        return new MediaItem(id, libraryId, kind, validTitle, validSortTitle, added, modified)
        {
            ParentId = parentId,
            Year = year,
            RootId = rootId,
            Path = path,
            DurationMs = durationMs,
            IndexNumber = indexNumber,
            IndexNumberEnd = indexNumberEnd,
            ExternalIds = externalIds ?? ExternalIds.Empty,
            Ratings = ratingList,
            Details = details ?? MediaItemDetails.Empty,
        };
    }

    private static void RequireServerSuppliedValues(Guid id, ItemKind kind, Guid? parentId, Guid? rootId, string? path)
    {
        if (kind == ItemKind.Unknown)
        {
            throw new ArgumentException("A stored item needs a known kind.", nameof(kind));
        }

        if (parentId is { } parent)
        {
            DomainRules.RequireId(parent, nameof(parentId));
            if (parent == id)
            {
                throw new ArgumentException("An item cannot be its own parent.", nameof(parentId));
            }
        }

        if (rootId is { } root)
        {
            DomainRules.RequireId(root, nameof(rootId));
        }

        if ((rootId is null) != (path is null))
        {
            throw new ArgumentException("A root and a path are given together or not at all.", nameof(path));
        }
    }

    private static bool IsCleanRelativePath(string path) =>
        path.Length is > 0 and <= MaxPathLength
        && !path.Contains('\0', StringComparison.Ordinal)
        && path.Split('/').All(segment => segment is not ("" or "." or ".."));
}
