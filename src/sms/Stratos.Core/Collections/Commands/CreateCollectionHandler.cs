// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Access;
using Stratos.Core.Ids;
using Stratos.Core.Items;
using Stratos.Core.Results;
using Stratos.Sdk.Collections;

namespace Stratos.Core.Collections.Commands;

/// <summary>Makes a collection by hand (COLL-01): a profile's own, or a server collection for a server admin.</summary>
/// <param name="collections">Stores the collection.</param>
/// <param name="policy">Checks that the person may see the first titles.</param>
/// <param name="ids">Creates the identifier.</param>
/// <param name="time">The clock.</param>
/// <param name="items">Reads the items after checking their visibility.</param>
public sealed class CreateCollectionHandler(ICollectionRepository collections, IContentAccessPolicy policy, IIdGenerator ids, TimeProvider time, IMediaItemRepository items)
{
    /// <summary>Makes the collection.</summary>
    /// <param name="request">The collection and its first titles.</param>
    /// <param name="editor">Who asks.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The stored collection, or <see cref="CollectionErrors.ServerAdminOnly"/>, a validation error of
    /// <see cref="Collection.Create"/>, <see cref="CollectionErrors.TooManyItems"/>, or <see cref="MediaItemErrors.NotFound"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<Collection>> HandleAsync(CreateCollectionRequest request, CollectionEditor editor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var isServer = request.Owner == CollectionOwner.Server;
        if (isServer && !editor.IsServerAdmin)
        {
            return CollectionErrors.ServerAdminOnly;
        }

        var now = time.GetUtcNow();
        var created = Collection.Create(
            ids.NewId(), isServer ? null : editor.ProfileId, request.Name, request.SortName, request.Overview, request.Order ?? CollectionOrder.Release, null, now);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var itemIds = request.ItemIds ?? [];
        var checkedItems = await CollectionEditing.CheckItemsAsync(policy, items, itemIds, editor, cancellationToken).ConfigureAwait(false);
        if (checkedItems.IsFailure)
        {
            return checkedItems.Error;
        }

        var collection = created.Value;
        var added = collection.AddItems(itemIds, null, isAutomatic: false, now);
        if (added.IsFailure)
        {
            return added.Error;
        }

        await collections.AddAsync(collection, cancellationToken).ConfigureAwait(false);
        return collection;
    }
}
