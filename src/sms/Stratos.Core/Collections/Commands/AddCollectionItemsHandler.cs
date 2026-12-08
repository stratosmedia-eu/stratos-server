// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Access;
using Stratos.Core.Collections.Queries;
using Stratos.Core.Items;
using Stratos.Core.Results;
using Stratos.Sdk.Collections;

namespace Stratos.Core.Collections.Commands;

/// <summary>Adds titles to a collection by hand (COLL-01).</summary>
/// <param name="collections">Loads and stores the collection.</param>
/// <param name="queries">Tells whether the person sees a server collection.</param>
/// <param name="policy">Checks that the person may see the titles.</param>
/// <param name="time">The clock.</param>
/// <param name="items">Reads the items after checking their visibility.</param>
public sealed class AddCollectionItemsHandler(ICollectionRepository collections, ICollectionQueries queries, IContentAccessPolicy policy, TimeProvider time, IMediaItemRepository items)
{
    /// <summary>Adds the titles.</summary>
    /// <param name="id">The collection.</param>
    /// <param name="request">The titles and where they go.</param>
    /// <param name="editor">Who asks.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The changed collection, or <see cref="CollectionErrors.NotFound"/>, <see cref="CollectionErrors.ServerAdminOnly"/>,
    /// <see cref="MediaItemErrors.NotFound"/>, <see cref="CollectionErrors.IndexInvalid"/>, or <see cref="CollectionErrors.TooManyItems"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<Collection>> HandleAsync(Guid id, AddCollectionItemsRequest request, CollectionEditor editor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var loaded = await CollectionEditing.LoadAsync(collections, queries, id, editor, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var itemIds = request.ItemIds ?? [];
        var checkedItems = await CollectionEditing.CheckItemsAsync(policy, items, itemIds, editor, cancellationToken).ConfigureAwait(false);
        if (checkedItems.IsFailure)
        {
            return checkedItems.Error;
        }

        var collection = loaded.Value;
        var added = collection.AddItems(itemIds, request.Index, isAutomatic: false, time.GetUtcNow());
        if (added.IsFailure)
        {
            return added.Error;
        }

        return await collections.UpdateAsync(collection, cancellationToken).ConfigureAwait(false) ? collection : CollectionErrors.NotFound(id);
    }
}
