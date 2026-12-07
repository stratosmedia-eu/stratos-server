// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;

namespace Stratos.Plugin.Photos.Scanning;

/// <summary>
/// Resolves a picture or video to a photo item (kind <c>photo</c>), titled by its file name. A file in a folder belongs
/// to the album that folder is (kind <c>photoAlbum</c>, created once per folder); a file in the root has no album.
/// </summary>
internal sealed class PhotoItemResolver : IItemResolver
{
    /// <inheritdoc/>
    public MediaType MediaType => MediaType.Photo;

    /// <inheritdoc/>
    public ValueTask<ItemResolution?> ResolveAsync(ScanEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.IsDirectory || !PhotoFileTypes.IsPhotoFile(entry.Name))
        {
            return ValueTask.FromResult<ItemResolution?>(null);
        }

        var name = Path.GetFileNameWithoutExtension(entry.Name).Trim();
        var segments = entry.Path.Split('/');
        var album = segments.Length > 1 && Bounded(segments[^2].Trim()) is { Length: > 0 } folder ? new ItemIdentity(ItemKind.PhotoAlbum, folder) : null;
        return ValueTask.FromResult<ItemResolution?>(new ItemResolution(new ItemIdentity(ItemKind.Photo, Bounded(name.Length > 0 ? name : entry.Name)) { Parent = album }));
    }

    private static string Bounded(string value) => value.Length <= ItemIdentity.MaxTitleLength ? value : value[..ItemIdentity.MaxTitleLength];
}
