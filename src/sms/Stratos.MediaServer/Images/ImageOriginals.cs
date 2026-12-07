// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Stratos.Core.Items.Images;
using Stratos.Core.Libraries;
using Stratos.Core.Net;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.MediaServer.Configuration;

namespace Stratos.MediaServer.Images;

/// <summary>
/// Reads the original of an image: a file of a library root (through its storage provider, never from the disk path
/// directly, D-11), a picture inside a media file of a library root, or a download from an outside service, which is kept
/// in the cache directory after the first fetch.
/// </summary>
/// <param name="libraries">Finds the library root of a local image.</param>
/// <param name="rootResolver">Turns a root into a storage root with its logon.</param>
/// <param name="storageProviders">The storage providers.</param>
/// <param name="http">Makes the client for downloads; its handler refuses private addresses (SEC-03.2).</param>
/// <param name="options">The server's directories.</param>
/// <param name="time">The clock.</param>
/// <param name="embeddedReaders">Read pictures out of media files, one per kind of file (registered by plugins).</param>
/// <param name="uploads">Where the pictures people upload for collections are kept.</param>
internal sealed class ImageOriginals(
    ILibraryRepository libraries,
    IStorageRootResolver rootResolver,
    IEnumerable<IStorageProvider> storageProviders,
    IHttpClientFactory http,
    IOptions<StratosOptions> options,
    TimeProvider time,
    IEnumerable<IEmbeddedImageReader> embeddedReaders,
    CollectionArtworkFiles uploads)
{
    /// <summary>The name of the HTTP client for downloads.</summary>
    public const string HttpClientName = "stratos-images";

    /// <summary>The largest original the server reads, in bytes.</summary>
    public const long MaxBytes = 40L * 1024 * 1024;

    /// <summary>An original's bytes and what the tag is made of.</summary>
    /// <param name="Data">The encoded image.</param>
    /// <param name="SizeBytes">The size of the original.</param>
    /// <param name="ModifiedAt">When it last changed.</param>
    public sealed record Original(byte[] Data, long SizeBytes, DateTimeOffset ModifiedAt);

    /// <summary>Gets the directory for files that can be made again.</summary>
    public string ImageCacheDir => Path.Combine(options.Value.CacheDir, "images");

    /// <summary>Loads an original.</summary>
    /// <param name="source">Where it lies.</param>
    /// <param name="rootId">The library root of a local original.</param>
    /// <param name="location">The path below the root, or the https URL.</param>
    /// <param name="refresh">Whether a download is fetched again although the cache holds it.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The original, or the reason it cannot be read.</returns>
    public Task<Result<Original>> LoadAsync(ImageSource source, Guid? rootId, string location, bool refresh, CancellationToken cancellationToken) =>
        source switch
        {
            ImageSource.Local => LoadLocalAsync(rootId, location, cancellationToken),
            ImageSource.Embedded => LoadEmbeddedAsync(rootId, location, cancellationToken),
            ImageSource.Uploaded => LoadUploadedAsync(location, cancellationToken),
            _ => LoadRemoteAsync(location, refresh, cancellationToken),
        };

    private async Task<Result<Original>> LoadLocalAsync(Guid? rootId, string location, CancellationToken cancellationToken)
    {
        if (await FindRootAsync(rootId, location, cancellationToken).ConfigureAwait(false) is not var (provider, storageRoot))
        {
            return ImageErrors.NotFound;
        }

        var stat = await provider.StatAsync(storageRoot, location, cancellationToken).ConfigureAwait(false);
        if (stat.IsFailure)
        {
            return stat.Error;
        }

        if (stat.Value.IsDirectory || stat.Value.Size > MaxBytes)
        {
            return ImageErrors.Unreadable;
        }

        var opened = await provider.OpenReadAsync(storageRoot, location, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        await using (opened.Value.ConfigureAwait(false))
        {
            var data = await ReadLimitedAsync(opened.Value, cancellationToken).ConfigureAwait(false);
            return data is null ? ImageErrors.Unreadable : new Original(data, data.Length, stat.Value.ModifiedAt);
        }
    }

    // An upload for a collection: a file the server wrote itself in its data directory, found only through the pattern it names its files by.
    private async Task<Result<Original>> LoadUploadedAsync(string location, CancellationToken cancellationToken)
    {
        if (uploads.PathOf(location) is not { } path || !File.Exists(path))
        {
            return ImageErrors.NotFound;
        }

        var info = new FileInfo(path);
        if (info.Length > MaxBytes)
        {
            return ImageErrors.Unreadable;
        }

        var data = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        return new Original(data, data.Length, new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero));
    }

    // A picture inside a media file: the file may be far larger than an image, so it is read by the reader for its kind,
    // which seeks to the picture, and only the picture counts against MaxBytes.
    private async Task<Result<Original>> LoadEmbeddedAsync(Guid? rootId, string location, CancellationToken cancellationToken)
    {
        var reader = embeddedReaders.FirstOrDefault(each => each.CanRead(location));
        if (reader is null || await FindRootAsync(rootId, location, cancellationToken).ConfigureAwait(false) is not var (provider, storageRoot))
        {
            return ImageErrors.NotFound;
        }

        var stat = await provider.StatAsync(storageRoot, location, cancellationToken).ConfigureAwait(false);
        if (stat.IsFailure)
        {
            return stat.Error;
        }

        var opened = await provider.OpenReadAsync(storageRoot, location, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        await using (opened.Value.ConfigureAwait(false))
        {
            var picture = await reader.ReadAsync(opened.Value, location, cancellationToken).ConfigureAwait(false);
            if (picture.IsFailure)
            {
                return picture.Error;
            }

            return picture.Value.Length > MaxBytes ? ImageErrors.Unreadable : new Original(picture.Value, picture.Value.Length, stat.Value.ModifiedAt);
        }
    }

    // The storage provider and root of a library root, after the path guard: a relative path with '/' between segments and no '..'.
    private async Task<(IStorageProvider Provider, StorageRoot Root)?> FindRootAsync(Guid? rootId, string location, CancellationToken cancellationToken)
    {
        if (rootId is null || !StoragePath.IsValid(location))
        {
            return null;
        }

        var root = (await libraries.ListAsync(cancellationToken).ConfigureAwait(false)).SelectMany(library => library.Roots).FirstOrDefault(each => each.Id == rootId);
        var provider = root is null ? null : storageProviders.FirstOrDefault(each => each.Kind == root.Kind);
        return root is null || provider is null ? null : (provider, await rootResolver.ResolveAsync(root, cancellationToken).ConfigureAwait(false));
    }

    private async Task<Result<Original>> LoadRemoteAsync(string location, bool refresh, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(location, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            return ImageErrors.NotFound;
        }

        var cached = Path.Combine(ImageCacheDir, "remote", Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(location))));
        if (!refresh && File.Exists(cached))
        {
            var data = await File.ReadAllBytesAsync(cached, cancellationToken).ConfigureAwait(false);
            return new Original(data, data.Length, new DateTimeOffset(File.GetLastWriteTimeUtc(cached), TimeSpan.Zero));
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        Result<HttpResponseMessage> sent;
        try
        {
            sent = await GuardedHttp.SendAsync(http.CreateClient(HttpClientName), request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            return ImageErrors.DownloadFailed;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ImageErrors.DownloadFailed;
        }

        if (sent.IsFailure)
        {
            return ImageErrors.DownloadFailed;
        }

        using var response = sent.Value;
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxBytes)
        {
            return ImageErrors.DownloadFailed;
        }

        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var downloaded = await ReadLimitedAsync(body, cancellationToken).ConfigureAwait(false);
        if (downloaded is null)
        {
            return ImageErrors.Unreadable;
        }

        // Written beside the target and moved into place, so a reader never sees half a file.
        Directory.CreateDirectory(Path.GetDirectoryName(cached)!);
        var temporary = cached + "." + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) + ".tmp";
        await File.WriteAllBytesAsync(temporary, downloaded, cancellationToken).ConfigureAwait(false);
        File.Move(temporary, cached, overwrite: true);
        return new Original(downloaded, downloaded.Length, time.GetUtcNow());
    }

    // Reads a stream to its end, or null when it is longer than MaxBytes.
    private static async Task<byte[]?> ReadLimitedAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaxBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
