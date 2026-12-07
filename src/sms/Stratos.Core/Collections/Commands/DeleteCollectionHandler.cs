// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Collections.Queries;
using Stratos.Core.Results;

namespace Stratos.Core.Collections.Commands;

/// <summary>Deletes a collection (COLL-01). Its titles stay in their libraries.</summary>
/// <param name="collections">Loads and deletes the collection.</param>
/// <param name="queries">Tells whether the person sees a server collection.</param>
public sealed class DeleteCollectionHandler(ICollectionRepository collections, ICollectionQueries queries)
{
    /// <summary>Deletes the collection.</summary>
    /// <param name="id">The collection.</param>
    /// <param name="editor">Who asks.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, <see cref="CollectionErrors.NotFound"/>, or <see cref="CollectionErrors.ServerAdminOnly"/>.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> HandleAsync(Guid id, CollectionEditor editor, CancellationToken cancellationToken = default)
    {
        var loaded = await CollectionEditing.LoadAsync(collections, queries, id, editor, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        return await collections.DeleteAsync(id, cancellationToken).ConfigureAwait(false) ? Result.Success() : CollectionErrors.NotFound(id);
    }
}
