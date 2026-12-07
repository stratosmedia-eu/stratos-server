// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Stratos.Core.Collections;
using Stratos.Core.Items.Images;
using Stratos.Core.Results;
using Stratos.Sdk;

namespace Stratos.MediaServer.Images;

/// <summary>
/// Serves the images of items: the original unchanged, or a resized copy that is made once and kept in the cache
/// directory (VID-04.1). The answer's identity (ETag, type) is known before any pixel is read, so a client that already
/// has the picture gets a 304 without disk or share access.
/// </summary>
/// <remarks>
/// <para>
/// The format follows the client: WebP when it accepts it; otherwise JPEG, or PNG for a picture that came as PNG
/// (a logo with transparency). The ETag holds the image's tag, the size parameters, and the format, so a
/// changed original or another size is another entity.
/// </para>
/// <para>
/// The cache holds only files that can be made again; nothing in it is removed by the server yet (a new tag makes a
/// new file), so it can be emptied at any time.
/// </para>
/// </remarks>
/// <param name="images">The image records.</param>
/// <param name="originals">Reads the originals.</param>
/// <param name="processor">Resizes and encodes.</param>
/// <param name="collectionImages">The artwork of collections, for an identifier that is a collection's.</param>
internal sealed class ImageService(IItemImageStore images, ImageOriginals originals, IImageProcessor processor, ICollectionAutomationStore collectionImages) : IImageService
{
    // Decoded pictures are large; this keeps a burst of first requests from filling memory.
    private static readonly SemaphoreSlim _renders = new(Math.Clamp(Environment.ProcessorCount, 2, 8));

    /// <inheritdoc/>
    public async Task<Result<PreparedImage>> PrepareAsync(
        Guid itemId,
        ImageType type,
        int position,
        ImageRequest request,
        bool acceptsWebP,
        string? requiredTag = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The identifier is an item's or a collection's (COLL-02: a collection keeps its own artwork).
        var owned = await images.ListAsync(itemId, cancellationToken).ConfigureAwait(false);
        if (owned.Count == 0)
        {
            owned = await collectionImages.ListImagesAsync(itemId, cancellationToken).ConfigureAwait(false);
        }

        var image = owned.FirstOrDefault(each => each.Type == type && each.Position == position);
        if (image is null || (requiredTag is not null && !string.Equals(requiredTag, image.Tag, StringComparison.Ordinal)))
        {
            return ImageErrors.NotFound;
        }

        var normalized = request.Normalize();
        var isPng = image.Location.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
        if (normalized.IsOriginal)
        {
            return new PreparedImage(
                $"\"{image.Tag}\"",
                ContentTypeOf(image.Location),
                image.ModifiedAt,
                async token => await OpenOriginalAsync(image, token).ConfigureAwait(false));
        }

        var format = acceptsWebP ? ImageFormat.WebP : isPng ? ImageFormat.Png : ImageFormat.Jpeg;
        var key = Key(image, normalized, format);
        return new PreparedImage(
            $"\"{image.Tag}-{key}\"",
            format switch { ImageFormat.WebP => "image/webp", ImageFormat.Png => "image/png", _ => "image/jpeg" },
            image.ModifiedAt,
            token => OpenResizedAsync(image, normalized, format, key, token));
    }

    private async Task<Result<Stream>> OpenOriginalAsync(ItemImage image, CancellationToken cancellationToken)
    {
        var loaded = await originals.LoadAsync(image.Source, image.RootId, image.Location, refresh: false, cancellationToken).ConfigureAwait(false);
        return loaded.IsFailure ? loaded.Error : new MemoryStream(loaded.Value.Data, writable: false);
    }

    private async Task<Result<Stream>> OpenResizedAsync(ItemImage image, ImageRequest request, ImageFormat format, string key, CancellationToken cancellationToken)
    {
        var path = Path.Combine(originals.ImageCacheDir, "resized", image.ItemId.ToString("N", CultureInfo.InvariantCulture), image.Tag + "-" + key);
        if (File.Exists(path))
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
        }

        var loaded = await originals.LoadAsync(image.Source, image.RootId, image.Location, refresh: false, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        await _renders.WaitAsync(cancellationToken).ConfigureAwait(false);
        Result<byte[]> rendered;
        try
        {
            rendered = await Task.Run(() => processor.Render(loaded.Value.Data, request, format), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _renders.Release();
        }

        if (rendered.IsFailure)
        {
            return rendered.Error;
        }

        // Written beside the target and moved into place, so a reader never sees half a file.
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) + ".tmp";
        await File.WriteAllBytesAsync(temporary, rendered.Value, cancellationToken).ConfigureAwait(false);
        File.Move(temporary, path, overwrite: true);
        return new MemoryStream(rendered.Value, writable: false);
    }

    // Eight hex digits of everything that shapes the output besides the tag.
    private static string Key(ItemImage image, ImageRequest request, ImageFormat format)
    {
        var text = FormattableString.Invariant($"{image.Type}|{image.Position}|{request.MaxWidth}|{request.MaxHeight}|{request.FillWidth}|{request.FillHeight}|{request.Quality}|{format}");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)).AsSpan(0, 4)) + (format switch { ImageFormat.WebP => ".webp", ImageFormat.Png => ".png", _ => ".jpg" });
    }

    private static string ContentTypeOf(string location) =>
        Path.GetExtension(location).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg",
        };
}
