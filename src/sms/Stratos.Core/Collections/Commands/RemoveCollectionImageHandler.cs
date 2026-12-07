// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Collections.Queries;
using Stratos.Core.Items.Images;
using Stratos.Core.Results;
using Stratos.Sdk;

namespace Stratos.Core.Collections.Commands;

/// <summary>Removes a collection's own primary picture (COLL-05); clients then show posters of its titles again.</summary>
/// <param name="collections">Loads the collection.</param>
/// <param name="queries">Tells whether a profile sees a server collection.</param>
/// <param name="files">Stores the uploaded files.</param>
/// <param name="store">The collections' artwork.</param>
public sealed class RemoveCollectionImageHandler(
    ICollectionRepository collections,
    ICollectionQueries queries,
    ICollectionArtworkFiles files,
    ICollectionAutomationStore store)
{
    /// <summary>Removes the primary picture, uploaded or from an outside service. The other pictures of the collection stay.</summary>
    /// <param name="id">The collection.</param>
    /// <param name="editor">Who asks.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success (also when there was no picture), <see cref="CollectionErrors.NotFound"/>, or <see cref="CollectionErrors.ServerAdminOnly"/>.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> HandleAsync(Guid id, CollectionEditor editor, CancellationToken cancellationToken = default)
    {
        var loaded = await CollectionEditing.LoadAsync(collections, queries, id, editor, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var remaining = (await store.ListImagesAsync(id, cancellationToken).ConfigureAwait(false)).Where(image => image.Type != ImageType.Primary).ToArray();
        await store.ReplaceImagesAsync(id, remaining, cancellationToken).ConfigureAwait(false);
        await files.PruneAsync(id, [.. remaining.Where(image => image.Source == ImageSource.Uploaded).Select(image => image.Location)], cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }
}
