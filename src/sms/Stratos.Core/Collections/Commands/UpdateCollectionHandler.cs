// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Collections.Queries;
using Stratos.Core.Results;
using Stratos.Sdk.Collections;

namespace Stratos.Core.Collections.Commands;

/// <summary>Renames a collection and sets its description and order (COLL-01).</summary>
/// <param name="collections">Loads and stores the collection.</param>
/// <param name="queries">Tells whether the person sees a server collection.</param>
/// <param name="time">The clock.</param>
public sealed class UpdateCollectionHandler(ICollectionRepository collections, ICollectionQueries queries, TimeProvider time)
{
    /// <summary>Changes the collection.</summary>
    /// <param name="id">The collection.</param>
    /// <param name="request">Its fields as they should be.</param>
    /// <param name="editor">Who asks.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The changed collection, or <see cref="CollectionErrors.NotFound"/>, <see cref="CollectionErrors.ServerAdminOnly"/>,
    /// or a validation error of <see cref="Collection.Update"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<Collection>> HandleAsync(Guid id, UpdateCollectionRequest request, CollectionEditor editor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var loaded = await CollectionEditing.LoadAsync(collections, queries, id, editor, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var collection = loaded.Value;
        var updated = collection.Update(request.Name, request.SortName, request.Overview, request.Order, time.GetUtcNow());
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        return await collections.UpdateAsync(collection, cancellationToken).ConfigureAwait(false) ? collection : CollectionErrors.NotFound(id);
    }
}
