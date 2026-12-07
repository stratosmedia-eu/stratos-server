// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;

namespace Stratos.Storage.Local;

/// <summary>
/// Reads roots on the server's own file system, host mounts included (<see cref="StorageKind.Local"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Offline.</b> A root whose folder does not exist is offline: that is what a share that was not
/// mounted, or a disk that was not plugged in, looks like. A mount point that exists but is empty cannot
/// be told from an empty folder here; the scan's grace period covers that case (LIB-03.3).
/// </para>
/// <para>
/// <b>Links.</b> A symbolic link (or a junction on Windows) is followed and reported as its target, as long as
/// the target, after every link on the way, lies inside the root. A link that leads out of the root reads like a
/// link that points nowhere: left out of a listing, and "not found" by itself (SEC-06). So no caller (subtitles,
/// images, FFmpeg inputs) can read a file outside the library by forgetting the path guard (LIB-02). A root whose
/// location is itself a link is allowed: the check uses where the root finally leads. A file is read by the path the
/// links finally lead to, and on Linux the opened file is checked once more. What remains is the short time between
/// <see cref="GetFinalPath"/> and a tool (FFmpeg, direct play) opening that path itself.
/// </para>
/// <para>
/// The file system calls are blocking, and on a network mount they can take long, so each operation runs
/// on the thread pool.
/// </para>
/// </remarks>
public sealed partial class LocalStorageProvider : IStorageProvider
{
    private const string NotMounted = "The folder does not exist. If it is a mount, it is not mounted.";

    private static readonly EnumerationOptions _everything = new()
    {
        // Hidden and system entries are the caller's to skip. An unreadable directory is an answer, not a gap.
        AttributesToSkip = FileAttributes.None,
        IgnoreInaccessible = false,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false,
    };

    /// <inheritdoc/>
    public StorageKind Kind => StorageKind.Local;

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<StorageEntry>>> ListAsync(StorageRoot root, string path, CancellationToken cancellationToken = default)
    {
        var target = Target.Resolve(root, path);
        return target.Error is { } error
            ? Task.FromResult(Result.Failure<IReadOnlyList<StorageEntry>>(error))
            : Task.Run(() => Guard(target, () => Follow(target) is { } final ? List(final, path, cancellationToken) : Missing(target)), cancellationToken);
    }

    /// <inheritdoc/>
    public Task<Result<StorageEntry>> StatAsync(StorageRoot root, string path, CancellationToken cancellationToken = default)
    {
        var target = Target.Resolve(root, path);
        return target.Error is { } error
            ? Task.FromResult(Result.Failure<StorageEntry>(error))
            : Task.Run(() => Guard(target, () => Follow(target) is { } final ? Stat(final, path) : Missing(target)), cancellationToken);
    }

    /// <inheritdoc/>
    public Task<Result<Stream>> OpenReadAsync(StorageRoot root, string path, CancellationToken cancellationToken = default)
    {
        var target = Target.Resolve(root, path);
        return target.Error is { } error
            ? Task.FromResult(Result.Failure<Stream>(error))
            : Task.Run(() => Guard(target, () => Follow(target) is { } final ? Open(final) : Missing(target)), cancellationToken);
    }

    /// <summary>
    /// Gets the path of the file system a path of a local root stands for, by the same rules as every other method,
    /// for a tool that reads the file itself (FFmpeg, NSRC-04). Nothing is read from the disk.
    /// </summary>
    /// <param name="root">A local root.</param>
    /// <param name="path">The path, relative to the root.</param>
    /// <returns>
    /// The absolute path. Otherwise <see cref="StorageErrors.PathInvalid"/>, or <see cref="StorageErrors.Offline(string)"/>
    /// when the location is not an absolute path on this server.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">Thrown when the kind of <paramref name="root"/> is not <see cref="StorageKind.Local"/>.</exception>
    public static Result<string> GetFullPath(StorageRoot root, string path)
    {
        var target = Target.Resolve(root, path);
        return target.Error is { } error ? Result.Failure<string>(error) : target.FullPath;
    }

    /// <summary>
    /// Gets the path of the file system a path of a local root finally leads to, after every link on the way, for a tool
    /// that reads the file itself (FFmpeg). Unlike <see cref="GetFullPath"/> this reads the disk, and it refuses a path
    /// that leads out of the root, as every other method does.
    /// </summary>
    /// <param name="root">A local root.</param>
    /// <param name="path">The path, relative to the root.</param>
    /// <returns>
    /// The absolute path without links. Otherwise <see cref="StorageErrors.PathInvalid"/>, <see cref="StorageErrors.NotFound"/>
    /// when nothing is there or the path leads out of the root, or <see cref="StorageErrors.Offline(string)"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">Thrown when the kind of <paramref name="root"/> is not <see cref="StorageKind.Local"/>.</exception>
    public static Result<string> GetFinalPath(StorageRoot root, string path)
    {
        var target = Target.Resolve(root, path);
        if (target.Error is { } error)
        {
            return Result.Failure<string>(error);
        }

        return Guard(target, () => Follow(target) is { } final ? Result.Success(final.FullPath) : Missing(target));
    }

    /// <summary>
    /// Follows every link of a target, its root's included, and keeps the target only when it finally lies inside where the
    /// root finally leads.
    /// </summary>
    /// <returns>The target with link-free paths, or <c>null</c> when it does not exist, the links loop, or it leads out of the root.</returns>
    private static Target? Follow(Target target)
    {
        if (FinalPath.Resolve(target.RootPath) is not { } rootPath || FinalPath.Resolve(target.FullPath) is not { } fullPath)
        {
            return null;
        }

        return RootLocation.Contains(StorageKind.Local, rootPath, fullPath) ? new Target(rootPath, fullPath, null) : null;
    }

    private static Result<IReadOnlyList<StorageEntry>> List(Target target, string path, CancellationToken cancellationToken)
    {
        var directory = new DirectoryInfo(target.FullPath);
        if (!directory.Exists)
        {
            return File.Exists(target.FullPath) ? StorageErrors.NotADirectory : Missing(target);
        }

        var entries = new List<StorageEntry>();
        foreach (var info in directory.EnumerateFileSystemInfos("*", _everything))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (StoragePath.IsValidName(info.Name) && ToEntry(target, info, StoragePath.Combine(path, info.Name)) is { } entry)
            {
                entries.Add(entry);
            }
        }

        entries.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));
        return entries;
    }

    private static Result<StorageEntry> Stat(Target target, string path)
    {
        FileSystemInfo info = new DirectoryInfo(target.FullPath);
        if (!info.Exists)
        {
            info = new FileInfo(target.FullPath);
        }

        // A link that points nowhere exists as a link, but there is nothing to read behind it.
        return info.Exists && ToEntry(target, info, path) is { } entry ? entry : Missing(target);
    }

    private static Result<Stream> Open(Target target)
    {
        if (Directory.Exists(target.FullPath))
        {
            return StorageErrors.NotAFile;
        }

        if (!File.Exists(target.FullPath))
        {
            return Missing(target);
        }

        // Readers never block a writer: a file that is still being copied into the library can be read.
        var stream = new FileStream(target.FullPath, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.ReadWrite | FileShare.Delete,
            Options = FileOptions.Asynchronous,
        });

        // A folder of the checked path swapped for a link between the check and the open would lead elsewhere: on Linux
        // the kernel tells what the open file really is, and a file outside the root is closed again (SEC-06).
        if (OperatingSystem.IsLinux() && OpenedPath(stream) is { } opened && !RootLocation.Contains(StorageKind.Local, target.RootPath, opened))
        {
            stream.Dispose();
            return StorageErrors.NotFound;
        }

        return stream;
    }

    // The path the kernel holds for an open file, or null where /proc is not mounted.
    private static string? OpenedPath(FileStream stream) =>
        new FileInfo($"/proc/self/fd/{stream.SafeFileHandle.DangerousGetHandle()}").LinkTarget;

    /// <summary>Turns the file system's ways of saying "gone" and "not allowed" into results.</summary>
    private static Result<T> Guard<T>(Target target, Func<Result<T>> operation)
    {
        try
        {
            return operation();
        }
        catch (UnauthorizedAccessException)
        {
            return StorageErrors.AccessDenied;
        }
        catch (IOException exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            // Deleted between the check and the read.
            return Missing(target);
        }
        catch (IOException) when (!Directory.Exists(target.RootPath))
        {
            // A mount that went away mid-read fails in many ways (stale handle, host down, not connected).
            return StorageErrors.Offline(NotMounted);
        }
    }

    private static Error Missing(Target target) =>
        Directory.Exists(target.RootPath) ? StorageErrors.NotFound : StorageErrors.Offline(NotMounted);

    /// <summary>Describes an entry of a target whose paths are already link-free; a link in it is followed, but only inside the root.</summary>
    private static StorageEntry? ToEntry(Target within, FileSystemInfo info, string path)
    {
        var target = info.LinkTarget is null ? info : ResolveLink(within, info);
        if (target is null)
        {
            return null;
        }

        var modifiedAt = new DateTimeOffset(target.LastWriteTimeUtc, TimeSpan.Zero);
        return target is FileInfo file
            ? new StorageEntry(path, IsDirectory: false, file.Length, modifiedAt)
            : new StorageEntry(path, IsDirectory: true, Size: 0, modifiedAt);
    }

    private static FileSystemInfo? ResolveLink(Target within, FileSystemInfo link)
    {
        // The whole path, not only the link's own chain: its target may name a folder that is itself a link.
        // No final path: it points nowhere, or the chain of links never ends.
        if (FinalPath.Resolve(link.FullName) is not { } final || !RootLocation.Contains(StorageKind.Local, within.RootPath, final))
        {
            return null;
        }

        FileSystemInfo target = Directory.Exists(final) ? new DirectoryInfo(final) : new FileInfo(final);
        return target.Exists ? target : null;
    }

    /// <summary>A path of a root, resolved to a path of the file system, or the reason it cannot be.</summary>
    private readonly record struct Target(string RootPath, string FullPath, Error? Error)
    {
        public static Target Resolve(StorageRoot root, string path)
        {
            ArgumentNullException.ThrowIfNull(root);
            if (root.Kind != StorageKind.Local)
            {
                throw new ArgumentException($"The local storage provider cannot read a root of kind '{root.Kind}'.", nameof(root));
            }

            if (!StoragePath.IsValid(path))
            {
                return new(string.Empty, string.Empty, StorageErrors.PathInvalid);
            }

            // A location written on another operating system ('C:\Media' on Linux) is not a folder here.
            if (!Path.IsPathFullyQualified(root.Location))
            {
                return new(string.Empty, string.Empty, StorageErrors.Offline("The location is not an absolute path on this server."));
            }

            var rootPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root.Location));
            if (path.Length == 0)
            {
                return new(rootPath, rootPath, null);
            }

            // StoragePath already refuses '..'. This second check also covers what only the operating system
            // gives a meaning to, such as a segment 'C:' on Windows.
            var fullPath = Path.GetFullPath(Path.Join(rootPath, path.Replace(StoragePath.Separator, Path.DirectorySeparatorChar)));
            var prefix = Path.EndsInDirectorySeparator(rootPath) ? rootPath : rootPath + Path.DirectorySeparatorChar;
            return fullPath.StartsWith(prefix, StringComparison.Ordinal)
                ? new(rootPath, fullPath, null)
                : new(string.Empty, string.Empty, StorageErrors.PathInvalid);
        }
    }
}
