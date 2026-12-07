// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Collections;
using Stratos.Sdk;
using Stratos.Sdk.Collections;
using Stratos.Sdk.Items;

namespace Stratos.Core.Database.Rows;

/// <summary>A row of <c>collections</c> (COLL-01). See <see cref="LibraryRow"/> for why rows are shared.</summary>
public sealed class CollectionRow
{
    /// <summary>The columns in the order of the insert, for both providers.</summary>
    public const string Columns = "id, profile_id, name, sort_name, overview, item_order, source, source_key, date_created, date_modified";

    /// <summary>The parameters matching <see cref="Columns"/>.</summary>
    public const string Parameters = "@Id, @ProfileId, @Name, @SortName, @Overview, @ItemOrder, @Source, @SourceKey, @DateCreated, @DateModified";

    /// <summary>Gets or sets the identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the owning profile; <c>null</c> for a server collection.</summary>
    public Guid? ProfileId { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public required string Name { get; set; }

    /// <summary>Gets or sets the sort name.</summary>
    public required string SortName { get; set; }

    /// <summary>Gets or sets the description.</summary>
    public string? Overview { get; set; }

    /// <summary>Gets or sets the order, as stored (<see cref="EnumText"/>).</summary>
    public required string ItemOrder { get; set; }

    /// <summary>Gets or sets the kind of source of an automatic collection.</summary>
    public string? Source { get; set; }

    /// <summary>Gets or sets the identifier at the source.</summary>
    public string? SourceKey { get; set; }

    /// <summary>Gets or sets when it was created.</summary>
    public DateTimeOffset DateCreated { get; set; }

    /// <summary>Gets or sets when it last changed.</summary>
    public DateTimeOffset DateModified { get; set; }

    /// <summary>Describes a collection for a write statement.</summary>
    /// <param name="collection">The collection.</param>
    /// <returns>The row.</returns>
    public static CollectionRow From(Collection collection)
    {
        ArgumentNullException.ThrowIfNull(collection);
        return new()
        {
            Id = collection.Id,
            ProfileId = collection.ProfileId,
            Name = collection.Name,
            SortName = collection.SortName,
            Overview = collection.Overview,
            ItemOrder = EnumText.ToText(collection.Order),
            Source = collection.Source?.Kind,
            SourceKey = collection.Source?.Key,
            DateCreated = collection.DateCreated,
            DateModified = collection.DateModified,
        };
    }

    /// <summary>Builds the aggregate.</summary>
    /// <param name="items">The member rows, in position order.</param>
    /// <param name="exclusions">The exclusion rows.</param>
    /// <returns>The collection.</returns>
    public Collection ToEntity(IEnumerable<CollectionItemRow> items, IEnumerable<CollectionExclusionRow> exclusions) => new(
        Id,
        ProfileId,
        Name,
        SortName,
        Overview,
        EnumText.Parse<CollectionOrder>(ItemOrder),
        Source is { } kind && SourceKey is { } key ? new CollectionSource(kind, key) : null,
        DateCreated,
        DateModified,
        items.Select(row => new CollectionItem(row.ItemId, row.IsAutomatic, row.DateAdded)),
        exclusions.Select(row => new CollectionExclusion(row.ItemId, row.DateExcluded)));
}

/// <summary>A row of <c>collection_items</c> (COLL-01).</summary>
public sealed class CollectionItemRow
{
    /// <summary>Gets or sets the collection.</summary>
    public Guid CollectionId { get; set; }

    /// <summary>Gets or sets the item.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets the position, 0-based.</summary>
    public int Position { get; set; }

    /// <summary>Gets or sets a value indicating whether automation added the item.</summary>
    public bool IsAutomatic { get; set; }

    /// <summary>Gets or sets when it was added.</summary>
    public DateTimeOffset DateAdded { get; set; }

    /// <summary>Describes the members of a collection for the insert, positions 0, 1, 2, ….</summary>
    /// <param name="collection">The collection.</param>
    /// <returns>The rows.</returns>
    public static IEnumerable<CollectionItemRow> From(Collection collection)
    {
        ArgumentNullException.ThrowIfNull(collection);
        return collection.Items.Select((item, position) => new CollectionItemRow
        {
            CollectionId = collection.Id,
            ItemId = item.ItemId,
            Position = position,
            IsAutomatic = item.IsAutomatic,
            DateAdded = item.DateAdded,
        });
    }
}

/// <summary>A row of <c>collection_exclusions</c> (COLL-01).</summary>
public sealed class CollectionExclusionRow
{
    /// <summary>Gets or sets the collection.</summary>
    public Guid CollectionId { get; set; }

    /// <summary>Gets or sets the item.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets when it was removed by hand.</summary>
    public DateTimeOffset DateExcluded { get; set; }

    /// <summary>Describes the exclusions of a collection for the insert.</summary>
    /// <param name="collection">The collection.</param>
    /// <returns>The rows.</returns>
    public static IEnumerable<CollectionExclusionRow> From(Collection collection)
    {
        ArgumentNullException.ThrowIfNull(collection);
        return collection.Exclusions.Select(exclusion => new CollectionExclusionRow
        {
            CollectionId = collection.Id,
            ItemId = exclusion.ItemId,
            DateExcluded = exclusion.DateExcluded,
        });
    }
}

/// <summary>What the collection queries read for one collection: its row and how many of its titles the profile may see.</summary>
public sealed class CollectionSummaryRow
{
    /// <summary>The columns the queries select, under the alias <c>c</c>, for both providers.</summary>
    public const string Columns = "c.id, c.profile_id, c.name, c.sort_name, c.overview, c.item_order, c.source, c.date_created, c.date_modified,"
        + " img.tag AS image_tag, img.blur_hash AS image_blur_hash, img.width AS image_width, img.height AS image_height";

    /// <summary>
    /// The join that brings in the collection's own picture (type <c>primary</c>, position 0: the one clients show), under the
    /// alias <c>img</c>; it follows <c>FROM collections AS c</c>. The primary key makes it at most one row per collection.
    /// </summary>
    public const string ImageJoin = "LEFT JOIN collection_images AS img ON img.collection_id = c.id AND img.type = 'primary' AND img.ordinal = 0";

    /// <summary>Gets or sets the identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the owning profile; <c>null</c> for a server collection.</summary>
    public Guid? ProfileId { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public required string Name { get; set; }

    /// <summary>Gets or sets the sort name.</summary>
    public required string SortName { get; set; }

    /// <summary>Gets or sets the description.</summary>
    public string? Overview { get; set; }

    /// <summary>Gets or sets the order, as stored.</summary>
    public required string ItemOrder { get; set; }

    /// <summary>Gets or sets the kind of source of an automatic collection.</summary>
    public string? Source { get; set; }

    /// <summary>Gets or sets how many of its titles the profile may see.</summary>
    public long ItemCount { get; set; }

    /// <summary>Gets or sets when it was created.</summary>
    public DateTimeOffset DateCreated { get; set; }

    /// <summary>Gets or sets when it last changed.</summary>
    public DateTimeOffset DateModified { get; set; }

    /// <summary>Gets or sets the tag of the collection's own picture; <c>null</c> when it has none.</summary>
    public string? ImageTag { get; set; }

    /// <summary>Gets or sets the BlurHash of the picture.</summary>
    public string? ImageBlurHash { get; set; }

    /// <summary>Gets or sets the width of the picture, in pixels.</summary>
    public int? ImageWidth { get; set; }

    /// <summary>Gets or sets the height of the picture, in pixels.</summary>
    public int? ImageHeight { get; set; }

    /// <summary>Builds the API read model.</summary>
    /// <returns>The collection as the profile sees it.</returns>
    public CollectionDto ToDto() => new()
    {
        Id = Id,
        Name = Name,
        SortName = SortName,
        Overview = Overview,
        Order = EnumText.Parse<CollectionOrder>(ItemOrder),
        Owner = ProfileId is null ? CollectionOwner.Server : CollectionOwner.Profile,
        Source = Source,
        ItemCount = checked((int)ItemCount),
        DateCreated = DateCreated,
        DateModified = DateModified,
        Image = ImageTag is { } tag && ImageBlurHash is { } blurHash && ImageWidth is { } width && ImageHeight is { } height
            ? new ImageInfoDto(ImageType.Primary, CollectionImageUrl.For(Id, tag), blurHash, width, height)
            : null,
    };
}
