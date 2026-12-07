// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Images;
using Stratos.Sdk;

namespace Stratos.Plugin.JellyfinCompat.Browsing;

/// <summary>
/// The image records of a page of items, looked up by item, with the rules that turn Stratos' image roles into
/// Jellyfin's: an item without a primary image shows its thumb (an episode's still) as "Primary".
/// </summary>
internal sealed class ItemImages
{
    private readonly ILookup<Guid, ItemImage> _byItem;

    /// <summary>Initializes the lookup.</summary>
    /// <param name="images">The images of the page's items and of their series.</param>
    public ItemImages(IEnumerable<ItemImage> images) => _byItem = images.ToLookup(image => image.ItemId);

    /// <summary>Finds the image an item shows as its "Primary".</summary>
    /// <param name="itemId">The item.</param>
    /// <returns>The primary image, else the thumb, else <c>null</c>.</returns>
    public ItemImage? Primary(Guid itemId) => Of(itemId, ImageType.Primary) ?? Of(itemId, ImageType.Thumb);

    /// <summary>Finds the first image of a role.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="type">The role.</param>
    /// <returns>The image, or <c>null</c>.</returns>
    public ItemImage? Of(Guid itemId, ImageType type) =>
        _byItem[itemId].Where(image => image.Type == type).OrderBy(image => image.Position).FirstOrDefault();

    /// <summary>Lists the backdrops of an item in the order of their index.</summary>
    /// <param name="itemId">The item.</param>
    /// <returns>The backdrops; empty when there are none.</returns>
    public IReadOnlyList<ItemImage> Backdrops(Guid itemId) =>
        [.. _byItem[itemId].Where(image => image.Type == ImageType.Backdrop).OrderBy(image => image.Position)];

    /// <summary>Loads the images a page needs: its own items' and their series'.</summary>
    /// <param name="store">The image store.</param>
    /// <param name="items">The items of the page.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The lookup.</returns>
    public static async Task<ItemImages> LoadAsync(IItemImageStore store, IEnumerable<Core.Items.Queries.BrowseItem> items, CancellationToken cancellationToken)
    {
        var ids = items.SelectMany(item => item.SeriesId is { } series ? new[] { item.Id, series } : [item.Id]).Distinct().ToArray();
        return new ItemImages(await store.ListAsync(ids, cancellationToken));
    }
}
