// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Collections.Queries;
using Stratos.Core.Items.Images;
using Stratos.Core.Results;
using Stratos.Sdk;

namespace Stratos.Core.Collections.Commands;

/// <summary>
/// Sets a collection's own picture from an upload (COLL-05). The picture goes through the same rules as every image (VID-04):
/// it is measured, gets a BlurHash and a tag, and is served resized from the original. A profile changes its own
/// collections, a server admin the server collections.
/// </summary>
/// <param name="collections">Loads the collection.</param>
/// <param name="queries">Tells whether a profile sees a server collection.</param>
/// <param name="files">Stores the uploaded file.</param>
/// <param name="ingestor">Measures the picture and makes its record.</param>
/// <param name="store">The collections' artwork.</param>
public sealed class SetCollectionImageHandler(
    ICollectionRepository collections,
    ICollectionQueries queries,
    ICollectionArtworkFiles files,
    IImageIngestor ingestor,
    ICollectionAutomationStore store)
{
    /// <summary>Replaces the collection's primary picture.</summary>
    /// <param name="id">The collection.</param>
    /// <param name="data">The uploaded bytes.</param>
    /// <param name="editor">Who asks.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The picture's record, or <see cref="CollectionErrors.NotFound"/>, <see cref="CollectionErrors.ServerAdminOnly"/>,
    /// <see cref="ImageErrors.TooLarge"/>, or <see cref="ImageErrors.Unreadable"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="data"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<ItemImage>> HandleAsync(Guid id, Stream data, CollectionEditor editor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        var loaded = await CollectionEditing.LoadAsync(collections, queries, id, editor, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var saved = await files.SaveAsync(id, data, cancellationToken).ConfigureAwait(false);
        if (saved.IsFailure)
        {
            return saved.Error;
        }

        var ingested = await ingestor.IngestAsync(id, ImageType.Primary, 0, ImageSource.Uploaded, null, saved.Value, cancellationToken).ConfigureAwait(false);
        if (ingested.IsFailure)
        {
            await files.PruneAsync(id, await KeptLocationsAsync(id, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
            return ingested.Error;
        }

        var others = (await store.ListImagesAsync(id, cancellationToken).ConfigureAwait(false)).Where(image => image.Type != ImageType.Primary);
        await store.ReplaceImagesAsync(id, [.. others, ingested.Value], cancellationToken).ConfigureAwait(false);
        await files.PruneAsync(id, [saved.Value], cancellationToken).ConfigureAwait(false);
        return ingested.Value;
    }

    private async Task<IReadOnlyCollection<string>> KeptLocationsAsync(Guid id, CancellationToken cancellationToken) =>
        [.. (await store.ListImagesAsync(id, cancellationToken).ConfigureAwait(false)).Where(image => image.Source == ImageSource.Uploaded).Select(image => image.Location)];
}
