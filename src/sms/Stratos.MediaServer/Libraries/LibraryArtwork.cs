// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Extensions.Options;
using SkiaSharp;
using Stratos.Core.Items.Images;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Images;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.MediaServer.Libraries;

/// <summary>Which picture of a library: the wide card, or the small icon of the top bar and the side menu (LIB-08).</summary>
internal enum LibraryArtworkKind
{
    /// <summary>The card picture: 640 by 360 pixels.</summary>
    Card,

    /// <summary>The icon: 64 by 64 pixels.</summary>
    Icon,
}

/// <summary>
/// The pictures of a library (LIB-08.1, 08.2 for rasters). Without an upload, a library shows the default of its media type and
/// content: the brand v3 library picture (BRD-11.1, built into the server), scaled to the card and the icon and re-encoded to WebP
/// once, kept in memory. A type the brand has no picture for (home videos) gets a pictogram in the brand ink on the brand accent,
/// drawn with Skia shapes (no text, no fonts). An uploaded JPEG, PNG or WebP is checked by its
/// first bytes, re-encoded to WebP at both sizes (metadata dropped, through the same image code as the posters) and kept under
/// <c>{DataDir}/library-covers/{library}</c>, never next to the media.
/// </summary>
/// <remarks>
/// The brand pictures carry no text: clients write the library's name. The server image has no system fonts, so the fallback
/// pictogram is shapes only.
/// SVG uploads are not accepted yet (LIB-08.2, a later step).
/// </remarks>
/// <param name="images">Decodes and re-encodes the pictures.</param>
/// <param name="options">The server options (the data folder).</param>
internal sealed class LibraryArtwork(IImageProcessor images, IOptions<StratosOptions> options)
{
    /// <summary>The largest upload, in bytes.</summary>
    public const long MaxUploadBytes = 5L * 1024 * 1024;

    /// <summary>The card width in pixels.</summary>
    public const int CardWidth = 640;

    /// <summary>The card height in pixels.</summary>
    public const int CardHeight = 360;

    /// <summary>The icon side in pixels.</summary>
    public const int IconSide = 64;

    /// <summary>The largest request body the upload accepts, in bytes: the picture and the form around it.</summary>
    public const long MaxRequestBytes = 6L * 1024 * 1024;

    // The brand's accent (DESIGN.md, Accent #00A8FF) and its primary background (#0A0A0F), for the default artwork.
    private static readonly SKColor Accent = new(0x00, 0xA8, 0xFF);
    private static readonly SKColor Ink = new(0x0A, 0x0A, 0x0F);
    private static readonly ConcurrentDictionary<(MediaType Type, LibraryContent? Content, LibraryArtworkKind Kind), byte[]> Defaults = new();

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>The picture to show: the library's upload when there is one, else the default of its media type.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="mediaType">The library's media type (for the default).</param>
    /// <param name="content">The library's content (films, series or home videos), for a video library's default.</param>
    /// <param name="kind">The card or the icon.</param>
    /// <param name="cancellationToken">Token to cancel the read.</param>
    /// <returns>The picture as WebP.</returns>
    public async Task<byte[]> ReadAsync(Guid libraryId, MediaType mediaType, LibraryContent? content, LibraryArtworkKind kind, CancellationToken cancellationToken = default)
    {
        var path = FileOf(libraryId, kind);
        return File.Exists(path)
            ? await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false)
            : DefaultOf(mediaType, content, kind);
    }

    /// <summary>Stores an uploaded picture for a library, at the card and the icon size.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="source">The uploaded bytes (at most <see cref="MaxUploadBytes"/>).</param>
    /// <param name="cancellationToken">Token to cancel the write.</param>
    /// <returns>Success, or <see cref="LibraryErrors.CoverTooLarge"/>, <see cref="LibraryErrors.CoverFormat"/>, or the picture's decode error.</returns>
    public async Task<Result> SaveCustomAsync(Guid libraryId, byte[] source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Length > MaxUploadBytes)
        {
            return LibraryErrors.CoverTooLarge;
        }

        if (!IsRaster(source))
        {
            return LibraryErrors.CoverFormat;
        }

        var card = images.Render(source, new ImageRequest { FillWidth = CardWidth, FillHeight = CardHeight }, ImageFormat.WebP);
        if (card.IsFailure)
        {
            return card.Error;
        }

        var icon = images.Render(source, new ImageRequest { FillWidth = IconSide, FillHeight = IconSide }, ImageFormat.WebP);
        if (icon.IsFailure)
        {
            return icon.Error;
        }

        Directory.CreateDirectory(FolderOf(libraryId));
        await WriteAsync(FileOf(libraryId, LibraryArtworkKind.Card), card.Value, cancellationToken).ConfigureAwait(false);
        await WriteAsync(FileOf(libraryId, LibraryArtworkKind.Icon), icon.Value, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>Removes a library's upload, so the default shows again.</summary>
    /// <param name="libraryId">The library.</param>
    public void DeleteCustom(Guid libraryId)
    {
        var folder = FolderOf(libraryId);
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>The default picture of a media type and content, made once and kept in memory.</summary>
    /// <param name="mediaType">The media type.</param>
    /// <param name="content">The content of a video library; <c>null</c> for other media types.</param>
    /// <param name="kind">The card or the icon.</param>
    /// <returns>The picture as WebP.</returns>
    public static byte[] DefaultOf(MediaType mediaType, LibraryContent? content, LibraryArtworkKind kind) =>
        Defaults.GetOrAdd((mediaType, content, kind), key => Draw(key.Type, key.Content, key.Kind));

    /// <summary>The brand v3 picture of a library's media type and content (BRD-11.1), or <c>null</c> when the brand has none.</summary>
    /// <param name="mediaType">The media type.</param>
    /// <param name="content">The content of a video library; <c>null</c> for other media types.</param>
    /// <returns>The file name, for example <c>stratos-library-movies.png</c>.</returns>
    internal static string? BrandPictureOf(MediaType mediaType, LibraryContent? content) => (mediaType, content) switch
    {
        (MediaType.Video, LibraryContent.Series) => "stratos-library-shows.png",
        (MediaType.Video, LibraryContent.HomeVideos) => null,
        (MediaType.Video, _) => "stratos-library-movies.png",
        (MediaType.Music, _) => "stratos-library-music.png",
        (MediaType.Audiobook, _) => "stratos-library-audiobooks.png",
        (MediaType.Podcast, _) => "stratos-library-podcasts.png",
        (MediaType.Ebook, _) => "stratos-library-ebooks.png",
        (MediaType.Comic, _) => "stratos-library-comics.png",
        _ => null,
    };

    private static byte[] Draw(MediaType mediaType, LibraryContent? content, LibraryArtworkKind kind)
    {
        var width = kind == LibraryArtworkKind.Card ? CardWidth : IconSide;
        var height = kind == LibraryArtworkKind.Card ? CardHeight : IconSide;
        if (BrandPictureOf(mediaType, content) is { } file && BrandPictures.Read(file) is { } png && Scale(png, width, height) is { } scaled)
        {
            return scaled;
        }

        // The pictogram is centred: large on the card, filling most of the small icon.
        var side = height * (kind == LibraryArtworkKind.Card ? 0.56f : 0.8f);
        var area = new SKRect((width - side) / 2f, (height - side) / 2f, (width + side) / 2f, (height + side) / 2f);
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        surface.Canvas.Clear(Accent);
        Pictogram.Draw(surface.Canvas, mediaType, content, area, Ink, Accent);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Webp, 90);
        return data.ToArray();
    }

    // The brand picture filled into the target size (centre crop), as WebP. Null when the picture cannot be decoded.
    private static byte[]? Scale(byte[] png, int width, int height)
    {
        using var source = SKBitmap.Decode(png);
        if (source is null)
        {
            return null;
        }

        var scale = Math.Max((float)width / source.Width, (float)height / source.Height);
        var cropWidth = width / scale;
        var cropHeight = height / scale;
        var crop = new SKRect((source.Width - cropWidth) / 2f, (source.Height - cropHeight) / 2f, (source.Width + cropWidth) / 2f, (source.Height + cropHeight) / 2f);
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var image = SKImage.FromBitmap(source);
        surface.Canvas.DrawImage(image, crop, new SKRect(0, 0, width, height), new SKSamplingOptions(SKCubicResampler.Mitchell));
        using var snapshot = surface.Snapshot();
        using var data = snapshot.Encode(SKEncodedImageFormat.Webp, 90);
        return data.ToArray();
    }

    // JPEG starts FF D8 FF; PNG has its eight-byte signature; WebP is a RIFF container of type WEBP.
    private static bool IsRaster(ReadOnlySpan<byte> bytes) =>
        (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        || (bytes.Length >= PngSignature.Length && bytes[..PngSignature.Length].SequenceEqual(PngSignature))
        || (bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8));

    private static async Task WriteAsync(string path, byte[] bytes, CancellationToken cancellationToken)
    {
        // Written beside the final name and moved, so a reader never sees half a file.
        var partial = path + ".part";
        await File.WriteAllBytesAsync(partial, bytes, cancellationToken).ConfigureAwait(false);
        File.Move(partial, path, overwrite: true);
    }

    private string FolderOf(Guid libraryId) => Path.Combine(options.Value.DataDir, "library-covers", libraryId.ToString("N", CultureInfo.InvariantCulture));

    private string FileOf(Guid libraryId, LibraryArtworkKind kind) =>
        Path.Combine(FolderOf(libraryId), kind == LibraryArtworkKind.Card ? "card.webp" : "icon.webp");
}
