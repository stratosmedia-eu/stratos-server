// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Items;

/// <summary>
/// Loads and saves <see cref="MediaItem"/> aggregates and the streams they own. Write side only:
/// lists and detail pages come from <see cref="Queries.IMediaItemQueries"/>.
/// </summary>
/// <remarks>
/// These methods return what is stored, without the visibility filter: they serve commands (scan,
/// metadata refresh), which decide access before they load.
/// </remarks>
public interface IMediaItemRepository
{
    /// <summary>Loads one item.</summary>
    /// <param name="id">The identifier of the item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The item, or <c>null</c> when none has this identifier.</returns>
    Task<MediaItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Loads the item at a path, so a scan can tell a known file from a new one.</summary>
    /// <param name="rootId">The identifier of the library root.</param>
    /// <param name="path">The path relative to the root, as in <see cref="MediaItem.Path"/>.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The item, or <c>null</c> when the root has none at this path.</returns>
    Task<MediaItem?> GetByPathAsync(Guid rootId, string path, CancellationToken cancellationToken = default);

    /// <summary>Loads the items directly below an item.</summary>
    /// <param name="parentId">The identifier of the parent item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The children, ordered by sort title. Empty when there are none.</returns>
    Task<IReadOnlyList<MediaItem>> GetChildrenAsync(Guid parentId, CancellationToken cancellationToken = default);

    /// <summary>Stores a new item.</summary>
    /// <param name="item">The item to store.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, or <see cref="MediaItemErrors.PathTaken"/>.</returns>
    Task<Result> AddAsync(MediaItem item, CancellationToken cancellationToken = default);

    /// <summary>Replaces a stored item with the given state.</summary>
    /// <param name="item">The new state. Its identifier selects the item to replace.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, or <see cref="MediaItemErrors.NotFound"/> or <see cref="MediaItemErrors.PathTaken"/>.</returns>
    Task<Result> UpdateAsync(MediaItem item, CancellationToken cancellationToken = default);

    /// <summary>Deletes an item, everything below it, and what belongs to them (streams, playback states).</summary>
    /// <param name="id">The identifier of the item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when an item was deleted; <c>false</c> when none had this identifier.</returns>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Loads the streams of an item's file.</summary>
    /// <param name="itemId">The identifier of the item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The streams, ordered by index. Empty when the item has none or does not exist.</returns>
    Task<IReadOnlyList<MediaStream>> GetStreamsAsync(Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>Replaces all streams of an item with the result of a new probe.</summary>
    /// <param name="itemId">The identifier of the item.</param>
    /// <param name="streams">The streams of the file, each index once.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, or <see cref="MediaItemErrors.NotFound"/>.</returns>
    Task<Result> ReplaceStreamsAsync(Guid itemId, IReadOnlyList<MediaStream> streams, CancellationToken cancellationToken = default);
}
