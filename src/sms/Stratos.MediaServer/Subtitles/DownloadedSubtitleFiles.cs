// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Microsoft.Extensions.Options;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Core.Subtitles;
using Stratos.MediaServer.Configuration;

namespace Stratos.MediaServer.Subtitles;

/// <summary>
/// The <see cref="IDownloadedSubtitleFiles"/> (BAB-02.2): <c>{DataDir}/downloaded-subtitles/{item}</c>. They are not a cache:
/// nothing can make them again.
/// </summary>
/// <param name="options">Where the data folder is.</param>
internal sealed class DownloadedSubtitleFiles(IOptions<StratosOptions> options) : IDownloadedSubtitleFiles
{
    /// <summary>The folder below the data folder.</summary>
    public const string FolderName = "downloaded-subtitles";

    /// <inheritdoc/>
    public async Task<Result<DownloadedSubtitleFile>> WriteAsync(Guid itemId, string name, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default)
    {
        var path = PathOf(itemId, name);
        Directory.CreateDirectory(FolderOf(itemId));
        if (File.Exists(path))
        {
            return StorageErrors.AlreadyExists;
        }

        // Written beside the final name and moved, so a reader never sees half a file.
        var temporary = Path.Combine(FolderOf(itemId), $".{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllBytesAsync(temporary, content, cancellationToken).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: false);
        }
        catch (IOException) when (File.Exists(path))
        {
            return StorageErrors.AlreadyExists;
        }
        finally
        {
            File.Delete(temporary);
        }

        return Describe(new FileInfo(path));
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<DownloadedSubtitleFile>> ListAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var folder = new DirectoryInfo(FolderOf(itemId));
        IReadOnlyList<DownloadedSubtitleFile> files = folder.Exists
            ? [.. folder.EnumerateFiles().Where(file => !file.Name.StartsWith('.')).OrderBy(file => file.Name, StringComparer.Ordinal).Select(Describe)]
            : [];
        return Task.FromResult(files);
    }

    /// <inheritdoc/>
    public Task<Result<Stream>> OpenReadAsync(Guid itemId, string name, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = PathOf(itemId, name);
        return Task.FromResult(File.Exists(path)
            ? Result.Success<Stream>(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan))
            : Result.Failure<Stream>(StorageErrors.NotFound));
    }

    private static DownloadedSubtitleFile Describe(FileInfo file) => new(file.Name, file.Length, new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero));

    private string FolderOf(Guid itemId) => Path.Combine(options.Value.DataDir, FolderName, itemId.ToString("N", CultureInfo.InvariantCulture));

    // The name is one segment, so it cannot leave the item's folder.
    private string PathOf(Guid itemId, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return StoragePath.IsValidName(name) && !name.StartsWith('.')
            ? Path.Combine(FolderOf(itemId), name)
            : throw new ArgumentException("A downloaded subtitle needs a plain file name.", nameof(name));
    }
}
