// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Microsoft.Extensions.Options;
using Stratos.Core.Items.Images;
using Stratos.Core.Trickplay;
using Stratos.MediaServer.Configuration;
using Stratos.Sdk.Items;

namespace Stratos.MediaServer.Trickplay;

/// <summary>
/// Reads sprites from <c>{CacheDir}/trickplay/{item}/</c> (<see cref="ITrickplayReader"/>). A JPEG sheet is converted from the
/// WebP sheet the first time it is asked for (SkiaSharp, quality 75) and kept beside it, so the Jellyfin apps get the format they
/// expect while Stratos clients keep the smaller WebP. When the sprites are made again the folder is replaced, and the JPEGs with it.
/// </summary>
/// <param name="options">The server options (cache folder).</param>
/// <param name="processor">Decodes and encodes pictures.</param>
internal sealed class TrickplayReader(IOptions<StratosOptions> options, IImageProcessor processor) : ITrickplayReader
{
    private const int JpegQuality = 75;

    /// <inheritdoc/>
    public async Task<TrickplayDto?> GetAsync(Guid itemId, CancellationToken cancellationToken = default) =>
        await TrickplayJobHandler.ReadManifestAsync(DirectoryOf(itemId), cancellationToken).ConfigureAwait(false) is { SheetCount: > 0 } manifest
            ? new TrickplayDto(
                manifest.IntervalMs, manifest.ThumbnailWidth, manifest.ThumbnailHeight, manifest.Columns, manifest.Rows,
                manifest.ThumbnailCount, manifest.SheetCount, manifest.Fingerprint)
            : null;

    /// <inheritdoc/>
    public async Task<TrickplaySheetFile?> GetSheetAsync(Guid itemId, int index, TrickplayImageFormat format, CancellationToken cancellationToken = default)
    {
        var directory = DirectoryOf(itemId);
        if (await TrickplayJobHandler.ReadManifestAsync(directory, cancellationToken).ConfigureAwait(false) is not { } manifest
            || index < 0 || index >= manifest.SheetCount)
        {
            return null;
        }

        var webp = Path.Combine(directory, string.Create(CultureInfo.InvariantCulture, $"sheet-{index}.webp"));
        if (!File.Exists(webp))
        {
            return null;
        }

        var etag = string.Create(CultureInfo.InvariantCulture, $"\"{manifest.Fingerprint}-{index}-{(format == TrickplayImageFormat.Jpeg ? "j" : "w")}\"");
        if (format == TrickplayImageFormat.WebP)
        {
            return new TrickplaySheetFile(webp, "image/webp", etag, new FileInfo(webp).Length);
        }

        var jpeg = Path.ChangeExtension(webp, ".jpg");
        if (!File.Exists(jpeg))
        {
            var rendered = processor.Render(await File.ReadAllBytesAsync(webp, cancellationToken).ConfigureAwait(false), new ImageRequest { Quality = JpegQuality }, ImageFormat.Jpeg);
            if (rendered.IsFailure)
            {
                return null;
            }

            // Written beside the sheet under a temporary name and moved into place, so a second request never reads half a file.
            var temporary = jpeg + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                await File.WriteAllBytesAsync(temporary, rendered.Value, cancellationToken).ConfigureAwait(false);
                File.Move(temporary, jpeg, overwrite: true);
            }
            catch (DirectoryNotFoundException)
            {
                // The sprites were made again while this ran; the folder is gone.
                return null;
            }
            finally
            {
                File.Delete(temporary);
            }
        }

        return new TrickplaySheetFile(jpeg, "image/jpeg", etag, new FileInfo(jpeg).Length);
    }

    private string DirectoryOf(Guid itemId) => Path.Combine(options.Value.CacheDir, "trickplay", itemId.ToString("N", CultureInfo.InvariantCulture));
}
