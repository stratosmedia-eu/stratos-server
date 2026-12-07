// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Items.Images;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Core.Storage;
using Stratos.Plugin.Ebooks.Model;
using Stratos.Plugin.Ebooks.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Ebooks.Stages;

/// <summary>
/// Gives an EPUB its cover: the image its manifest names, read through <see cref="EpubCoverReader"/> and stored in the
/// image store (VID-04). PDFs have no cover yet (that needs a renderer). A book without a cover is not an error.
/// </summary>
/// <param name="images">The items' images.</param>
/// <param name="ingestor">Reads and stores an image.</param>
internal sealed class EbookImagesStage(IItemImageStore images, IImageIngestor ingestor) : IScanStage
{
    /// <inheritdoc/>
    public ScanPhase Phase => ScanPhase.FetchingImages;

    /// <inheritdoc/>
    public async Task<Result> RunAsync(Library library, MediaItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(item);
        if (library.MediaType != MediaType.Ebook || item.Kind != ItemKind.Book || item.RootId is not { } rootId || item.Path is not { } path
            || EbookFileTypes.GetFormat(path) != BookFormat.Epub
            || (await images.ListAsync(item.Id, cancellationToken).ConfigureAwait(false)).Any(image => image.Type == ImageType.Primary))
        {
            return Result.Success();
        }

        var cover = await ingestor.IngestAsync(item.Id, ImageType.Primary, 0, ImageSource.Embedded, rootId, path, cancellationToken).ConfigureAwait(false);
        if (cover.IsSuccess)
        {
            await images.ReplaceAsync(item.Id, [cover.Value], cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        // An unreachable share is retried; a book without a cover (or with an unreadable one) is simply without.
        return StorageErrors.IsOffline(cover.Error) ? cover.Error : Result.Success();
    }
}
