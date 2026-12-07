// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;

namespace Stratos.Storage.Local;

/// <summary>
/// Watches roots on the server's own file system with <see cref="FileSystemWatcher"/> (LIB-04.1;
/// <see cref="StorageKind.Local"/>).
/// </summary>
/// <remarks>
/// <para>
/// Every event is reported as the path of the entry it names; a rename reports both names. An overflowing buffer or a
/// watcher error is reported as <see cref="StorageChange.LostTrack"/>: the caller looks at the whole root again.
/// </para>
/// <para>
/// A name that is not a valid <see cref="StoragePath"/> segment (a backslash in a Linux file name) is reported as the
/// folder that contains it, because the provider does not list such an entry either.
/// </para>
/// <para>
/// On Linux each watched folder costs one inotify watch; a library larger than <c>fs.inotify.max_user_watches</c> folders
/// cannot be watched (<see cref="StorageErrors.WatchUnavailable(string)"/>) and is scanned on a schedule instead.
/// Changes made on another machine to a network mount are often not reported at all, which the scheduled safety-net
/// scan covers.
/// </para>
/// </remarks>
public sealed class LocalStorageWatcher : IStorageWatcher
{
    /// <inheritdoc/>
    public StorageKind Kind => StorageKind.Local;

    /// <inheritdoc/>
    public Result<IDisposable> Watch(StorageRoot root, Action<StorageChange> onChange)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(onChange);
        if (root.Kind != StorageKind.Local)
        {
            throw new ArgumentException($"The local storage watcher cannot watch a root of kind '{root.Kind}'.", nameof(root));
        }

        if (!Path.IsPathFullyQualified(root.Location))
        {
            return StorageErrors.Offline("The location is not an absolute path on this server.");
        }

        var rootPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root.Location));
        if (!Directory.Exists(rootPath))
        {
            return StorageErrors.Offline("The folder does not exist. If it is a mount, it is not mounted.");
        }

        var watcher = new FileSystemWatcher(rootPath)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,

            // The largest buffer Windows allows; a full one is reported as lost track, not as silence.
            InternalBufferSize = 64 * 1024,
        };

        void Report(string fullPath) => onChange(new StorageChange(ToStoragePath(rootPath, fullPath)));
        watcher.Created += (_, args) => Report(args.FullPath);
        watcher.Changed += (_, args) => Report(args.FullPath);
        watcher.Deleted += (_, args) => Report(args.FullPath);
        watcher.Renamed += (_, args) =>
        {
            Report(args.OldFullPath);
            Report(args.FullPath);
        };
        watcher.Error += (_, _) => onChange(StorageChange.LostTrack);

        try
        {
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            watcher.Dispose();
            return StorageErrors.WatchUnavailable(exception.Message);
        }

        return Result.Success<IDisposable>(watcher);
    }

    /// <summary>Turns a full path from an event into the deepest valid <see cref="StoragePath"/> that contains it.</summary>
    /// <param name="rootPath">The full path of the root, without a trailing separator.</param>
    /// <param name="fullPath">The full path of the event.</param>
    /// <returns>The path relative to the root; empty for the root itself or anything that is not below it.</returns>
    internal static string ToStoragePath(string rootPath, string fullPath)
    {
        var relative = Path.GetRelativePath(rootPath, fullPath);
        if (relative == "." || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(relative))
        {
            return StoragePath.Root;
        }

        var path = StoragePath.Root;
        foreach (var segment in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!StoragePath.IsValidName(segment))
            {
                break;
            }

            path = StoragePath.Combine(path, segment);
        }

        return path;
    }
}
