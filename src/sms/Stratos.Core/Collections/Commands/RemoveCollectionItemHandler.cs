// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Collections.Queries;
using Stratos.Core.Results;

namespace Stratos.Core.Collections.Commands;

/// <summary>Removes a title from a collection by hand (COLL-01); from an automatic collection, for good (COLL-02).</summary>
/// <param name="collections">Loads and stores the collection.</param>
/// <param name="queries">Tells whether the person sees a server collection.</param>
/// <param name="time">The clock.</param>
public sealed class RemoveCollectionItemHandler(ICollectionRepository collections, ICollectionQueries queries, TimeProvider time)
{
    /// <summary>Removes the title.</summary>
    /// <param name="id">The collection.</param>
    /// <param name="itemId">The title.</param>
    /// <param name="editor">Who asks.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, or <see cref="CollectionErrors.NotFound"/>, <see cref="CollectionErrors.ServerAdminOnly"/>, or <see cref="CollectionErrors.NotMember"/>.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public Task<Result> HandleAsync(Guid id, Guid itemId, CollectionEditor editor, CancellationToken cancellationToken = default) =>
        RemoveItemsAsync(id, [itemId], editor, cancellationToken);

    /// <summary>Removes titles together, writing the collection after all members have been checked.</summary>
    /// <param name="id">The collection.</param>
    /// <param name="itemIds">The titles.</param>
    /// <param name="editor">Who asks.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, or <see cref="CollectionErrors.NotFound"/>, <see cref="CollectionErrors.ServerAdminOnly"/>, or <see cref="CollectionErrors.NotMember"/>.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> RemoveItemsAsync(Guid id, IReadOnlyList<Guid> itemIds, CollectionEditor editor, CancellationToken cancellationToken = default)
    {
        var loaded = await CollectionEditing.LoadAsync(collections, queries, id, editor, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var collection = loaded.Value;
        var removed = collection.RemoveItems(itemIds, time.GetUtcNow());
        if (removed.IsFailure)
        {
            return removed.Error;
        }

        return await collections.UpdateAsync(collection, cancellationToken).ConfigureAwait(false) ? Result.Success() : CollectionErrors.NotFound(id);
    }
}
