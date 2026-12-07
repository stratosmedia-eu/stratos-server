// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Items.Images;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Core.Storage;
using Stratos.Plugin.Comics.Model;
using Stratos.Plugin.Comics.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Comics.Stages;

/// <summary>
/// Gives a comic its cover: the front-cover page (else the first page), read through <see cref="ComicCoverReader"/> and
/// stored in the image store (VID-04). PDFs have no cover yet (that needs a renderer). A comic without one is not an error.
/// </summary>
/// <param name="images">The items' images.</param>
/// <param name="ingestor">Reads and stores an image.</param>
internal sealed class ComicImagesStage(IItemImageStore images, IImageIngestor ingestor) : IScanStage
{
    /// <inheritdoc/>
    public ScanPhase Phase => ScanPhase.FetchingImages;

    /// <inheritdoc/>
    public async Task<Result> RunAsync(Library library, MediaItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(item);
        if (library.MediaType != MediaType.Comic || item.Kind != ItemKind.ComicIssue || item.RootId is not { } rootId || item.Path is not { } path
            || ComicFileTypes.GetFormat(path) is null or ComicFormat.Pdf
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

        // An unreachable share is retried; a comic without a cover (or with an unreadable one) is simply without.
        return StorageErrors.IsOffline(cover.Error) ? cover.Error : Result.Success();
    }
}
