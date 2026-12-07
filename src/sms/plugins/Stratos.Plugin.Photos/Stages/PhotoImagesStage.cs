// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Items.Images;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Core.Storage;
using Stratos.Plugin.Photos.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Photos.Stages;

/// <summary>
/// Gives a photo its picture in the image store (VID-04), read through <see cref="PhotoThumbnailReader"/>; the store
/// resizes it for lists. Videos have none yet. A photo whose picture cannot be read is not an error.
/// </summary>
/// <param name="images">The items' images.</param>
/// <param name="ingestor">Reads and stores an image.</param>
internal sealed class PhotoImagesStage(IItemImageStore images, IImageIngestor ingestor) : IScanStage
{
    /// <inheritdoc/>
    public ScanPhase Phase => ScanPhase.FetchingImages;

    /// <inheritdoc/>
    public async Task<Result> RunAsync(Library library, MediaItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(item);
        if (library.MediaType != MediaType.Photo || item.Kind != ItemKind.Photo || item.RootId is not { } rootId || item.Path is not { } path
            || !PhotoFileTypes.IsPicture(path)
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

        // An unreachable share is retried; a photo without a readable picture (or with an unreadable one) is simply without.
        return StorageErrors.IsOffline(cover.Error) ? cover.Error : Result.Success();
    }
}
