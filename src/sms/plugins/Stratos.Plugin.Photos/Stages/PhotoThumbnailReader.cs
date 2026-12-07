// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Images;
using Stratos.Core.Results;
using Stratos.Plugin.Photos.Reading;
using Stratos.Plugin.Photos.Scanning;

namespace Stratos.Plugin.Photos.Stages;

/// <summary>
/// The picture a photo shows in lists, for an embedded image served (and resized) through VID-04's image store: a JPEG,
/// PNG, or WebP is its own picture; a HEIC shows the JPEG thumbnail its EXIF carries, because the image store cannot
/// decode HEIC. Videos have none yet (a frame needs FFmpeg).
/// </summary>
internal sealed class PhotoThumbnailReader : IEmbeddedImageReader
{
    /// <summary>The largest picture served as its own thumbnail source, in bytes.</summary>
    public const long MaxPictureBytes = 64 * 1024 * 1024;

    /// <inheritdoc/>
    public bool CanRead(string path) => PhotoFileTypes.IsPicture(path);

    /// <inheritdoc/>
    public async Task<Result<byte[]>> ReadAsync(Stream file, string path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(path);
        var extension = Path.GetExtension(path);
        if (extension.Equals(".heic", StringComparison.OrdinalIgnoreCase) || extension.Equals(".heif", StringComparison.OrdinalIgnoreCase))
        {
            return ExifLocator.Find(file) is { } exif && ExifReader.ReadThumbnail(exif) is { } thumbnail ? thumbnail : ImageErrors.NotFound;
        }

        if (file.Length is 0 or > MaxPictureBytes)
        {
            return ImageErrors.NotFound;
        }

        file.Seek(0, SeekOrigin.Begin);
        var bytes = new byte[file.Length];
        await file.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
        return bytes;
    }
}
