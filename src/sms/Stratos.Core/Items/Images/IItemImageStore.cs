// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Items.Images;

/// <summary>Stores the image records of items (VID-04). Pixels are never stored here.</summary>
public interface IItemImageStore
{
    /// <summary>Lists the images of one item.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The images ordered by role name (backdrop, logo, primary, thumb), then position; empty when the item has none.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<IReadOnlyList<ItemImage>> ListAsync(Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>Lists the images of several items at once, for a page of a list.</summary>
    /// <param name="itemIds">The items.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The images of all of them, ordered by item, role, position.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<IReadOnlyList<ItemImage>> ListAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default);

    /// <summary>Replaces all images of an item with the given ones, in one transaction.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="images">The new images; every one must belong to <paramref name="itemId"/>. May be empty.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the images are stored.</returns>
    /// <exception cref="ArgumentException">Thrown when an image belongs to another item.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task ReplaceAsync(Guid itemId, IReadOnlyList<ItemImage> images, CancellationToken cancellationToken = default);
}
