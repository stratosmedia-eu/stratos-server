// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Stratos.Core.Collections;
using Stratos.Core.Items.Images;
using Stratos.Core.Results;
using Stratos.MediaServer.Configuration;

namespace Stratos.MediaServer.Images;

/// <summary>
/// Stores the pictures uploaded for collections in <c>{DataDir}/collection-artwork/&lt;collection&gt;/&lt;hash&gt;.&lt;ext&gt;</c> (COLL-05).
/// The kind of picture is decided by its first bytes, never by the client's content type or file name; the file name is
/// the hash of the content, so the same picture uploaded twice is one file and a new picture is a new tag.
/// </summary>
/// <param name="options">The server's directories.</param>
internal sealed partial class CollectionArtworkFiles(IOptions<StratosOptions> options) : ICollectionArtworkFiles
{
    /// <summary>The folder below the data directory.</summary>
    public const string FolderName = "collection-artwork";

    /// <summary>Gets the directory of the uploaded pictures.</summary>
    public string Directory => Path.Combine(options.Value.DataDir, FolderName);

    /// <summary>Gets the absolute path of a stored picture.</summary>
    /// <param name="location">The location from <see cref="SaveAsync"/>.</param>
    /// <returns>The path, or <see langword="null"/> when the location is not one this class made (so nothing outside the folder is ever read).</returns>
    public string? PathOf(string location) =>
        LocationPattern().IsMatch(location) ? Path.Combine(Directory, location.Replace('/', Path.DirectorySeparatorChar)) : null;

    /// <inheritdoc/>
    public async Task<Result<string>> SaveAsync(Guid collectionId, Stream data, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await data.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > ICollectionArtworkFiles.MaxBytes)
            {
                return ImageErrors.TooLarge;
            }

            buffer.Write(chunk, 0, read);
        }

        var bytes = buffer.ToArray();
        if (ExtensionOf(bytes) is not { } extension)
        {
            return ImageErrors.Unreadable;
        }

        var folder = collectionId.ToString("N", CultureInfo.InvariantCulture);
        var name = Convert.ToHexStringLower(SHA256.HashData(bytes).AsSpan(0, 16)) + extension;
        var path = Path.Combine(Directory, folder, name);
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Written beside the target and moved into place, so a reader never sees half a file.
        var temporary = path + "." + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) + ".tmp";
        await File.WriteAllBytesAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);
        File.Move(temporary, path, overwrite: true);
        return folder + "/" + name;
    }

    /// <inheritdoc/>
    public Task PruneAsync(Guid collectionId, IReadOnlyCollection<string> keep, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(keep);
        var folder = Path.Combine(Directory, collectionId.ToString("N", CultureInfo.InvariantCulture));
        if (System.IO.Directory.Exists(folder))
        {
            var kept = keep.Select(PathOf).OfType<string>().ToHashSet(StringComparer.Ordinal);
            foreach (var file in System.IO.Directory.EnumerateFiles(folder).Where(file => !kept.Contains(file)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                File.Delete(file);
            }

            if (!System.IO.Directory.EnumerateFileSystemEntries(folder).Any())
            {
                System.IO.Directory.Delete(folder);
            }
        }

        return Task.CompletedTask;
    }

    // JPEG: FF D8 FF. PNG: 89 'PNG' 0D 0A 1A 0A. WebP: 'RIFF' size 'WEBP'.
    private static string? ExtensionOf(byte[] bytes) => bytes switch
    {
        [0xFF, 0xD8, 0xFF, ..] => ".jpg",
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, ..] => ".png",
        [0x52, 0x49, 0x46, 0x46, _, _, _, _, 0x57, 0x45, 0x42, 0x50, ..] => ".webp",
        _ => null,
    };

    [GeneratedRegex("^[0-9a-f]{32}/[0-9a-f]{32}\\.(jpg|png|webp)$", RegexOptions.CultureInvariant)]
    private static partial Regex LocationPattern();
}
