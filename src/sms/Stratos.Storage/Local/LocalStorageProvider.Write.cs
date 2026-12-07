// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;

namespace Stratos.Storage.Local;

/// <summary>The write side of the local provider (<see cref="IStorageWriter"/>).</summary>
/// <remarks>
/// <b>Links.</b> Every folder on the way is followed and must finally lie inside the root, as for reading (SEC-06), also a
/// folder this write has just created. A link at the target's own name is never followed: replacing it replaces the link.
/// </remarks>
public sealed partial class LocalStorageProvider : IStorageWriter
{
    // The error numbers of a write-protected file system: EROFS on Unix, ERROR_WRITE_PROTECT on Windows.
    private const int UnixReadOnlyFileSystem = 30;
    private const int WindowsWriteProtected = unchecked((int)0x80070013);

    // ERROR_SHARING_VIOLATION and ERROR_LOCK_VIOLATION: another program holds the file open.
    private const int WindowsSharingViolation = unchecked((int)0x80070020);
    private const int WindowsLockViolation = unchecked((int)0x80070021);

    /// <inheritdoc/>
    public Task<Result> WriteFileAsync(StorageRoot root, string path, ReadOnlyMemory<byte> content, bool overwrite = false, CancellationToken cancellationToken = default)
    {
        var target = Target.Resolve(root, path);
        if (target.Error is { } error)
        {
            return Task.FromResult(Result.Failure(error));
        }

        return path.Length == 0
            ? Task.FromResult(Result.Failure(StorageErrors.NotAFile))
            : Task.Run(() => WriteAsync(target.RootPath, path, content, overwrite, cancellationToken), cancellationToken);
    }

    private static async Task<Result> WriteAsync(string rootPath, string path, ReadOnlyMemory<byte> content, bool overwrite, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(rootPath) || FinalPath.Resolve(rootPath) is not { } finalRoot)
        {
            return StorageErrors.Offline(NotMounted);
        }

        try
        {
            var segments = path.Split(StoragePath.Separator);
            var folder = CreateFolders(finalRoot, segments.AsSpan(0, segments.Length - 1));
            return folder.IsFailure
                ? folder.Error
                : await ReplaceAsync(folder.Value, segments[^1], content, overwrite, cancellationToken).ConfigureAwait(false);
        }
        catch (PathTooLongException)
        {
            // A name or path the file system cannot hold: the caller's path is wrong, not the folder.
            return StorageErrors.PathInvalid;
        }
        catch (UnauthorizedAccessException)
        {
            return StorageErrors.NotWritable;
        }
        catch (IOException exception) when (IsInUse(exception))
        {
            return StorageErrors.InUse;
        }
        catch (IOException exception) when (IsWriteProtected(exception))
        {
            return StorageErrors.NotWritable;
        }
        catch (IOException) when (!Directory.Exists(rootPath))
        {
            // A mount that went away mid-write.
            return StorageErrors.Offline(NotMounted);
        }
    }

    // Walks to the target's folder, creating what is missing; the result has no links and lies inside the root.
    private static Result<string> CreateFolders(string finalRoot, ReadOnlySpan<string> names)
    {
        var current = finalRoot;
        foreach (var name in names)
        {
            var next = Path.Join(current, name);
            if (!Exists(next))
            {
                Directory.CreateDirectory(next);
            }

            if (FinalPath.Resolve(next) is not { } final || !RootLocation.Contains(StorageKind.Local, finalRoot, final))
            {
                return StorageErrors.NotFound;
            }

            if (!Directory.Exists(final))
            {
                return StorageErrors.NotADirectory;
            }

            current = final;
        }

        return current;
    }

    private static async Task<Result> ReplaceAsync(string folder, string name, ReadOnlyMemory<byte> content, bool overwrite, CancellationToken cancellationToken)
    {
        var destination = Path.Join(folder, name);
        if (Directory.Exists(destination))
        {
            return StorageErrors.NotAFile;
        }

        if (!overwrite && Exists(destination))
        {
            return StorageErrors.AlreadyExists;
        }

        // A short name of its own: the target's name may already be as long as the file system allows.
        var temporary = Path.Join(folder, $".stratos-{Guid.NewGuid():N}.tmp");
        var moved = false;
        try
        {
            var stream = new FileStream(temporary, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Options = FileOptions.Asynchronous });
            await using (stream.ConfigureAwait(false))
            {
                await stream.WriteAsync(content, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, destination, overwrite);
            moved = true;
            return Result.Success();
        }
        catch (IOException) when (!overwrite && File.Exists(temporary) && Exists(destination))
        {
            // Someone else wrote the file between the check and the move.
            return StorageErrors.AlreadyExists;
        }
        finally
        {
            if (!moved)
            {
                DeleteLeftover(temporary);
            }
        }
    }

    // Whether anything has this name, a link that leads nowhere included.
    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null;

    // Not a lack of permission: the lock goes when the other program lets go, so the write can be tried again.
    internal static bool IsInUse(IOException exception) =>
        OperatingSystem.IsWindows() && exception.HResult is WindowsSharingViolation or WindowsLockViolation;

    private static bool IsWriteProtected(IOException exception) =>
        exception.HResult == (OperatingSystem.IsWindows() ? WindowsWriteProtected : UnixReadOnlyFileSystem);

    private static void DeleteLeftover(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The write has failed already and says why; a temporary file that stays is harmless.
        }
    }
}
