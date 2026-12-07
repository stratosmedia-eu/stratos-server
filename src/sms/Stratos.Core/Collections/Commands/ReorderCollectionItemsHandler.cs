// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Collections.Queries;
using Stratos.Core.Results;
using Stratos.Sdk.Collections;

namespace Stratos.Core.Collections.Commands;

/// <summary>Sets the order of a collection's titles by hand (COLL-01); the collection's order becomes manual.</summary>
/// <param name="collections">Loads and stores the collection.</param>
/// <param name="queries">Tells whether the person sees a server collection and which titles they see.</param>
/// <param name="time">The clock.</param>
public sealed class ReorderCollectionItemsHandler(ICollectionRepository collections, ICollectionQueries queries, TimeProvider time)
{
    /// <summary>Sets the order.</summary>
    /// <param name="id">The collection.</param>
    /// <param name="request">The titles in their new order.</param>
    /// <param name="editor">Who asks.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The changed collection, or <see cref="CollectionErrors.NotFound"/>, <see cref="CollectionErrors.ServerAdminOnly"/>,
    /// <see cref="CollectionErrors.OrderInvalid"/>, or <see cref="CollectionErrors.NotMember"/> (also for a title the
    /// person may not see, so the answer reveals nothing about it).
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<Collection>> HandleAsync(Guid id, ReorderCollectionItemsRequest request, CollectionEditor editor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var loaded = await CollectionEditing.LoadAsync(collections, queries, id, editor, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var itemIds = request.ItemIds ?? [];
        var visible = (await queries.ListItemIdsAsync(id, editor.ProfileId, cancellationToken).ConfigureAwait(false)).ToHashSet();
        foreach (var itemId in itemIds)
        {
            if (!visible.Contains(itemId))
            {
                return CollectionErrors.NotMember(itemId);
            }
        }

        var collection = loaded.Value;
        var reordered = collection.Reorder(itemIds, time.GetUtcNow());
        if (reordered.IsFailure)
        {
            return reordered.Error;
        }

        return await collections.UpdateAsync(collection, cancellationToken).ConfigureAwait(false) ? collection : CollectionErrors.NotFound(id);
    }
}
