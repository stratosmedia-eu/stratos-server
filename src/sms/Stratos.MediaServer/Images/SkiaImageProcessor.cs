// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using BlurHashSharp;
using SkiaSharp;
using Stratos.Core.Items.Images;
using Stratos.Core.Results;

namespace Stratos.MediaServer.Images;

/// <summary>
/// Reads, resizes, and encodes pictures with SkiaSharp, and computes BlurHashes (VID-04.1, 04.2).
/// </summary>
/// <remarks>
/// A picture over <see cref="MaxPixels"/> is refused (a decoded bitmap takes four bytes per pixel). The BlurHash is taken from a
/// scaled-down decode, so a poster of several megapixels costs milliseconds. The EXIF orientation of a file is not applied.
/// </remarks>
internal sealed class SkiaImageProcessor : IImageProcessor
{
    /// <summary>Gets the most pixels an original may have.</summary>
    public const long MaxPixels = 80_000_000;

    private const int HashSide = 96;

    /// <inheritdoc/>
    public Result<ImageAnalysis> Analyze(ReadOnlySpan<byte> data)
    {
        using var codec = SKCodec.Create(SKData.CreateCopy(data));
        if (codec is null || !IsAcceptable(codec.Info))
        {
            return ImageErrors.Unreadable;
        }

        var info = codec.Info;
        var scale = Math.Min(1f, (float)HashSide / Math.Max(info.Width, info.Height));
        var size = codec.GetScaledDimensions(scale);
        using var bitmap = SKBitmap.Decode(codec, new SKImageInfo(Math.Max(1, size.Width), Math.Max(1, size.Height), SKColorType.Rgba8888, SKAlphaType.Premul));
        if (bitmap is null)
        {
            return ImageErrors.Unreadable;
        }

        // Components follow the shape of the picture: more across for a landscape, more down for a portrait.
        var ratio = (double)info.Width / info.Height;
        var (x, y) = ratio >= 1.2 ? (4, 3) : ratio <= 0.8 ? (3, 4) : (4, 4);
        var hash = CoreBlurHashEncoder.Encode(x, y, bitmap.Width, bitmap.Height, bitmap.GetPixelSpan(), bitmap.RowBytes, PixelFormat.RGB888x);
        return new ImageAnalysis(info.Width, info.Height, hash);
    }

    /// <inheritdoc/>
    public Result<byte[]> Render(ReadOnlySpan<byte> data, ImageRequest request, ImageFormat format)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var codec = SKCodec.Create(SKData.CreateCopy(data));
        if (codec is null || !IsAcceptable(codec.Info))
        {
            return ImageErrors.Unreadable;
        }

        using var source = SKBitmap.Decode(codec);
        if (source is null)
        {
            return ImageErrors.Unreadable;
        }

        var plan = Plan(source.Width, source.Height, request);
        using var target = new SKBitmap(plan.Width, plan.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(target))
        {
            if (format == ImageFormat.Jpeg)
            {
                // JPEG has no transparency: a transparent picture would turn black.
                canvas.Clear(SKColors.White);
            }

            using var image = SKImage.FromBitmap(source);
            canvas.DrawImage(image, plan.Source, new SKRect(0, 0, plan.Width, plan.Height), new SKSamplingOptions(SKCubicResampler.Mitchell));
        }

        using var output = SKImage.FromBitmap(target);
        var encoded = format switch
        {
            ImageFormat.WebP => SKEncodedImageFormat.Webp,
            ImageFormat.Png => SKEncodedImageFormat.Png,
            _ => SKEncodedImageFormat.Jpeg,
        };
        using var bytes = output.Encode(encoded, request.Quality ?? 85);
        return bytes is null ? ImageErrors.Unreadable : bytes.ToArray();
    }

    /// <summary>Works out the output size and the part of the original it shows.</summary>
    /// <param name="width">The width of the original.</param>
    /// <param name="height">The height of the original.</param>
    /// <param name="request">The wanted size.</param>
    /// <returns>The output size and the source rectangle.</returns>
    internal static (int Width, int Height, SKRect Source) Plan(int width, int height, ImageRequest request)
    {
        if (request.FillWidth is not null || request.FillHeight is not null)
        {
            // The box to cover; a missing side follows the picture's proportions. The picture is never enlarged.
            var boxWidth = request.FillWidth ?? (int)Math.Round((double)request.FillHeight!.Value * width / height);
            var boxHeight = request.FillHeight ?? (int)Math.Round((double)request.FillWidth!.Value * height / width);
            // A box larger than the picture shrinks, keeping its shape, until it fits inside it.
            var shrink = Math.Min(1d, Math.Min((double)width / boxWidth, (double)height / boxHeight));
            var outWidth = Math.Max(1, (int)Math.Round(boxWidth * shrink));
            var outHeight = Math.Max(1, (int)Math.Round(boxHeight * shrink));
            var wide = (double)width / height > (double)outWidth / outHeight;
            var sourceWidth = wide ? height * (double)outWidth / outHeight : width;
            var sourceHeight = wide ? height : width * (double)outHeight / outWidth;
            var left = (float)((width - sourceWidth) / 2);
            var top = (float)((height - sourceHeight) / 2);
            return (outWidth, outHeight, new SKRect(left, top, left + (float)sourceWidth, top + (float)sourceHeight));
        }

        var fit = 1d;
        if (request.MaxWidth is { } maxWidth)
        {
            fit = Math.Min(fit, (double)maxWidth / width);
        }

        if (request.MaxHeight is { } maxHeight)
        {
            fit = Math.Min(fit, (double)maxHeight / height);
        }

        return (Math.Max(1, (int)Math.Round(width * fit)), Math.Max(1, (int)Math.Round(height * fit)), new SKRect(0, 0, width, height));
    }

    private static bool IsAcceptable(SKImageInfo info) =>
        info.Width > 0 && info.Height > 0 && (long)info.Width * info.Height <= MaxPixels;
}
