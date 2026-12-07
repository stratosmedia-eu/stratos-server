// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Items;

namespace Stratos.Sdk.Collections;

/// <summary>A collection as lists show it (COLL-01).</summary>
public sealed record CollectionDto
{
    /// <summary>Gets the identifier.</summary>
    public required Guid Id { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the name the collection is sorted by.</summary>
    public required string SortName { get; init; }

    /// <summary>Gets the description, if it has one.</summary>
    public string? Overview { get; init; }

    /// <summary>Gets the order of its titles.</summary>
    public required CollectionOrder Order { get; init; }

    /// <summary>Gets who it belongs to.</summary>
    public required CollectionOwner Owner { get; init; }

    /// <summary>Gets where an automatic collection comes from (<c>tmdbCollection</c>, <c>comicStoryArc</c>); omitted for one made by hand.</summary>
    public string? Source { get; init; }

    /// <summary>Gets how many of its titles the asking profile may see.</summary>
    public required int ItemCount { get; init; }

    /// <summary>Gets when it was created.</summary>
    public required DateTimeOffset DateCreated { get; init; }

    /// <summary>Gets when it last changed.</summary>
    public required DateTimeOffset DateModified { get; init; }

    /// <summary>
    /// Gets the collection's own picture (uploaded by hand, or from TMDb for an automatic collection) with its BlurHash and a
    /// URL that changes when the picture changes; omitted when it has none, and clients then show posters of its titles.
    /// </summary>
    public ImageInfoDto? Image { get; init; }
}

/// <summary>A collection with its titles in order: only those the asking profile may see (DECISIONS.md D-13).</summary>
/// <param name="Collection">The collection.</param>
/// <param name="Items">The titles, in the collection's order.</param>
public sealed record CollectionDetailDto(CollectionDto Collection, IReadOnlyList<MediaItemSummaryDto> Items);

/// <summary>The body of <c>POST /api/v1/collections</c>.</summary>
/// <param name="Name">The name, 1 to 200 characters.</param>
/// <param name="Owner">Who it belongs to; a profile collection when omitted. Only server admins make server collections.</param>
/// <param name="SortName">The name to sort by; the name when omitted.</param>
/// <param name="Overview">A description, up to 10 000 characters.</param>
/// <param name="Order">The order of its titles; release order when omitted.</param>
/// <param name="ItemIds">The first titles, in order; may be empty.</param>
public sealed record CreateCollectionRequest(
    string Name,
    CollectionOwner? Owner = null,
    string? SortName = null,
    string? Overview = null,
    CollectionOrder? Order = null,
    IReadOnlyList<Guid>? ItemIds = null);

/// <summary>The body of <c>PUT /api/v1/collections/{id}</c>: the collection's own fields as they should be.</summary>
/// <param name="Name">The name, 1 to 200 characters.</param>
/// <param name="Order">The order of its titles.</param>
/// <param name="SortName">The name to sort by; the name when omitted.</param>
/// <param name="Overview">A description, up to 10 000 characters; none when omitted.</param>
public sealed record UpdateCollectionRequest(string Name, CollectionOrder Order, string? SortName = null, string? Overview = null);

/// <summary>The body of <c>POST /api/v1/collections/{id}/items</c>.</summary>
/// <param name="ItemIds">The titles to add, in order. Titles already in the collection stay where they are.</param>
/// <param name="Index">Where the new titles go, counted from 0 among the titles already there; at the end when omitted.</param>
public sealed record AddCollectionItemsRequest(IReadOnlyList<Guid> ItemIds, int? Index = null);

/// <summary>The body of <c>PUT /api/v1/collections/{id}/items/order</c>.</summary>
/// <param name="ItemIds">
/// Titles of the collection in their new order. Titles left out follow them in the order they had. Setting an order makes
/// the collection's order <see cref="CollectionOrder.Manual"/>.
/// </param>
public sealed record ReorderCollectionItemsRequest(IReadOnlyList<Guid> ItemIds);

/// <summary>The collection switches of a library (COLL-02, COLL-03). Body of <c>PUT /api/v1/libraries/{id}/collection-settings</c> and its answer.</summary>
/// <param name="Automatic">Whether collections are created automatically (TMDb collections for films).</param>
/// <param name="MinTitles">An automatic collection is created only when at least this many titles of the library belong to it, 1 to 100.</param>
/// <param name="Collapse">Whether the library lists a collection once instead of its titles.</param>
public sealed record LibraryCollectionSettingsDto(bool Automatic, int MinTitles, bool Collapse);

/// <summary>What to play for a collection (COLL-03.2). Answer of <c>GET /api/v1/collections/{id}/play-queue</c>.</summary>
/// <param name="CollectionId">The collection.</param>
/// <param name="ItemIds">The titles with a file the profile may see, in the collection's order.</param>
/// <param name="StartIndex">Where to start in <paramref name="ItemIds"/>: the first title not yet played; 0 when all are played or the list is empty.</param>
/// <param name="StartPositionMs">The position in that title to resume at, in milliseconds; 0 when it was not started.</param>
public sealed record CollectionPlayQueueDto(Guid CollectionId, IReadOnlyList<Guid> ItemIds, int StartIndex, long StartPositionMs);

