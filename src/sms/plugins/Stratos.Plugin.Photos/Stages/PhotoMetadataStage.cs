// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Core.Storage;
using Stratos.Plugin.Photos.Data;
using Stratos.Plugin.Photos.Model;
using Stratos.Plugin.Photos.Reading;
using Stratos.Plugin.Photos.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Photos.Stages;

/// <summary>
/// Reads a photo's EXIF through its root's storage provider (so SMB works) and stores date taken, camera, orientation,
/// size, and place; without a date in the file, the file's modification time is the date. The item takes the year.
/// Nothing is ever sent to an outside service. A file without readable EXIF is stored all the same.
/// </summary>
/// <param name="items">The server's items.</param>
/// <param name="store">The photo table.</param>
/// <param name="rootResolver">Turns a root into a storage root with its logon.</param>
/// <param name="storageProviders">Reads files of every kind of root.</param>
internal sealed class PhotoMetadataStage(IMediaItemRepository items, IPhotoStore store, IStorageRootResolver rootResolver, IEnumerable<IStorageProvider> storageProviders) : IScanStage
{
    /// <inheritdoc/>
    public ScanPhase Phase => ScanPhase.FetchingMetadata;

    /// <inheritdoc/>
    public async Task<Result> RunAsync(Library library, MediaItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(item);
        if (library.MediaType != MediaType.Photo || item.Kind != ItemKind.Photo || item.RootId is not { } rootId || item.Path is not { } path)
        {
            return Result.Success();
        }

        var root = library.Roots.FirstOrDefault(each => each.Id == rootId);
        var provider = root is null ? null : storageProviders.FirstOrDefault(each => each.Kind == root.Kind);
        if (root is null || provider is null)
        {
            return PhotoErrors.RootMissing;
        }

        var storageRoot = await rootResolver.ResolveAsync(root, cancellationToken).ConfigureAwait(false);
        var metadata = PhotoMetadata.Empty;
        if (PhotoFileTypes.IsPicture(path))
        {
            var opened = await provider.OpenReadAsync(storageRoot, path, cancellationToken).ConfigureAwait(false);
            if (opened.IsFailure)
            {
                return opened.Error == StorageErrors.NotFound ? Result.Success() : opened.Error;
            }

            await using (opened.Value.ConfigureAwait(false))
            {
                try
                {
                    metadata = ExifLocator.Find(opened.Value) is { } exif ? ExifReader.Read(exif) : PhotoMetadata.Empty;
                }
                catch (IOException)
                {
                    return PhotoErrors.FileUnreadable;
                }
            }
        }

        var (takenAt, source) = (metadata.TakenAt, metadata.TakenAtHasOffset ? "exif" : "exifLocal");
        if (takenAt is null)
        {
            var stat = await provider.StatAsync(storageRoot, path, cancellationToken).ConfigureAwait(false);
            if (stat.IsFailure && stat.Error != StorageErrors.NotFound)
            {
                return stat.Error;
            }

            (takenAt, source) = (stat.IsSuccess ? stat.Value.ModifiedAt.ToUniversalTime() : (DateTimeOffset?)null, "file");
        }

        await store.SavePhotoAsync(new PhotoDetails(item.Id, library.Id, PhotoFileTypes.IsVideo(path))
        {
            TakenAt = takenAt,
            TakenAtSource = takenAt is null ? null : source,
            CameraMake = metadata.Make,
            CameraModel = metadata.Model,
            Orientation = metadata.Orientation,
            Width = metadata.Width,
            Height = metadata.Height,
            Latitude = metadata.Latitude,
            Longitude = metadata.Longitude,
        }, cancellationToken).ConfigureAwait(false);

        if (takenAt is not { } date || date.Year == item.Year)
        {
            return Result.Success();
        }

        var dated = MediaItem.Create(
            item.Id, item.LibraryId, item.Kind, item.Title, item.DateAdded, item.ParentId, item.SortTitle, date.Year, item.RootId, item.Path,
            item.DurationMs, item.ExternalIds, item.Ratings, item.DateModified, item.IndexNumber, item.IndexNumberEnd);
        return dated.IsSuccess ? await items.UpdateAsync(dated.Value, cancellationToken).ConfigureAwait(false) : dated.Error;
    }
}
