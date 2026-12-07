// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Music.Tests;

/// <summary>A storage provider over a temporary folder, for stage tests: list, stat, and read, nothing else.</summary>
/// <param name="folder">The folder that stands for every root.</param>
internal sealed class FolderStorage(string folder) : IStorageProvider
{
    /// <inheritdoc/>
    public StorageKind Kind => StorageKind.Local;

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<StorageEntry>>> ListAsync(StorageRoot root, string path, CancellationToken cancellationToken = default)
    {
        var full = Path.Combine(folder, path);
        if (!Directory.Exists(full))
        {
            return Task.FromResult(Result.Failure<IReadOnlyList<StorageEntry>>(StorageErrors.NotFound));
        }

        IReadOnlyList<StorageEntry> entries = [.. Directory.EnumerateFileSystemEntries(full).Select(entry => Entry(Path.GetRelativePath(folder, entry).Replace('\\', '/')))];
        return Task.FromResult(Result.Success(entries));
    }

    /// <inheritdoc/>
    public Task<Result<StorageEntry>> StatAsync(StorageRoot root, string path, CancellationToken cancellationToken = default) =>
        Task.FromResult(File.Exists(Path.Combine(folder, path)) || Directory.Exists(Path.Combine(folder, path))
            ? Result.Success(Entry(path))
            : Result.Failure<StorageEntry>(StorageErrors.NotFound));

    /// <inheritdoc/>
    public Task<Result<Stream>> OpenReadAsync(StorageRoot root, string path, CancellationToken cancellationToken = default) =>
        Task.FromResult(File.Exists(Path.Combine(folder, path))
            ? Result.Success<Stream>(File.OpenRead(Path.Combine(folder, path)))
            : Result.Failure<Stream>(StorageErrors.NotFound));

    private StorageEntry Entry(string path)
    {
        var full = Path.Combine(folder, path);
        return Directory.Exists(full)
            ? new StorageEntry(path, true, 0, Directory.GetLastWriteTimeUtc(full))
            : new StorageEntry(path, false, new FileInfo(full).Length, File.GetLastWriteTimeUtc(full));
    }
}
