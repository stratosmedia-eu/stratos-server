// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Images;

namespace Stratos.Core.Collections;

/// <summary>The data the automatic collections need beyond <see cref="ICollectionRepository"/> (COLL-02). Both database providers implement it.</summary>
public interface ICollectionAutomationStore
{
    /// <summary>Gets the collection switches of a library.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The settings, or <c>null</c> when the library does not exist.</returns>
    Task<LibraryCollectionSettings?> GetSettingsAsync(Guid libraryId, CancellationToken cancellationToken = default);

    /// <summary>Sets the collection switches of a library.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="settings">The new settings.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the library exists and was changed.</returns>
    Task<bool> SetSettingsAsync(Guid libraryId, LibraryCollectionSettings settings, CancellationToken cancellationToken = default);

    /// <summary>
    /// Groups the items of a library by one of their external identifiers (<c>tmdb_collection</c>): every identifier that
    /// at least one item has, with those items.
    /// </summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="provider">The external identifier key.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>One group per identifier, ordered by identifier; empty when no item has one.</returns>
    Task<IReadOnlyList<CollectionGroup>> ListExternalIdGroupsAsync(Guid libraryId, string provider, CancellationToken cancellationToken = default);

    /// <summary>Lists the artwork of a collection.</summary>
    /// <param name="collectionId">The collection.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The images (with the collection's ID as <see cref="ItemImage.ItemId"/>), by type and position.</returns>
    Task<IReadOnlyList<ItemImage>> ListImagesAsync(Guid collectionId, CancellationToken cancellationToken = default);

    /// <summary>Replaces the artwork of a collection.</summary>
    /// <param name="collectionId">The collection.</param>
    /// <param name="images">The images; each must have <paramref name="collectionId"/> as <see cref="ItemImage.ItemId"/>.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the images are stored.</returns>
    /// <exception cref="ArgumentException">Thrown when an image belongs to another owner.</exception>
    Task ReplaceImagesAsync(Guid collectionId, IReadOnlyList<ItemImage> images, CancellationToken cancellationToken = default);
}
