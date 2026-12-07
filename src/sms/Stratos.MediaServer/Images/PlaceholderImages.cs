// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Globalization;
using Stratos.Core.Items.Images;
using Stratos.Core.Results;

namespace Stratos.MediaServer.Images;

/// <summary>
/// Serves the brand v3 item placeholders (BRD-11.2) from the pictures built into the server. Each size and format is rendered once and kept in memory, up to <see cref="MaxRenders"/> variants.
/// </summary>
/// <param name="processor">Resizes and encodes.</param>
internal sealed class PlaceholderImages(IImageProcessor processor) : IPlaceholderImages
{
    /// <summary>How many rendered variants stay in memory; past it a variant is rendered for each request.</summary>
    public const int MaxRenders = 256;

    private readonly ConcurrentDictionary<string, byte[]?> _originals = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte[]> _renders = new(StringComparer.Ordinal);

    /// <inheritdoc/>
    public Result<PreparedImage> Prepare(string name, ImageRequest request, bool acceptsWebP)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OriginalOf(name) is not { } original)
        {
            return ImageErrors.NotFound;
        }

        var normalized = request.Normalize();
        var format = acceptsWebP ? ImageFormat.WebP : ImageFormat.Png;
        var key = string.Create(
            CultureInfo.InvariantCulture,
            $"{name}-{normalized.MaxWidth}x{normalized.MaxHeight}-{normalized.FillWidth}x{normalized.FillHeight}-q{normalized.Quality}-{format}");
        var etag = $"\"{ItemPlaceholders.TagOf(name)}-{key}\"";
        return new PreparedImage(
            etag,
            acceptsWebP ? "image/webp" : "image/png",
            BrandPictures.Approved,
            _ => Task.FromResult(Render(original, normalized, format, key)));
    }

    private Result<Stream> Render(byte[] original, ImageRequest request, ImageFormat format, string key)
    {
        if (_renders.TryGetValue(key, out var cached))
        {
            return new MemoryStream(cached, writable: false);
        }

        var rendered = processor.Render(original, request, format);
        if (rendered.IsFailure)
        {
            return rendered.Error;
        }

        if (_renders.Count < MaxRenders)
        {
            _renders.TryAdd(key, rendered.Value);
        }

        return new MemoryStream(rendered.Value, writable: false);
    }

    private byte[]? OriginalOf(string name) =>
        ItemPlaceholders.AllNames.Contains(name)
            ? _originals.GetOrAdd(name, key => BrandPictures.Read($"stratos-placeholder-{key}.png"))
            : null;
}
