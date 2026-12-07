// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using SMBLibrary;
using Stratos.Core.Results;
using Stratos.Core.Storage;

namespace Stratos.Storage.Smb;

/// <summary>The write side of the SMB provider (<see cref="IStorageWriter"/>).</summary>
public sealed partial class SmbStorageProvider : IStorageWriter
{
    /// <inheritdoc/>
    public async Task<Result> WriteFileAsync(StorageRoot root, string path, ReadOnlyMemory<byte> content, bool overwrite = false, CancellationToken cancellationToken = default)
    {
        var target = Target.Resolve(root, path);
        if (target.Error is { } error)
        {
            return error;
        }

        if (path.Length == 0)
        {
            return StorageErrors.NotAFile;
        }

        // A write is not repeated after a lost connection (it may have been done), and a temporary file that the lost
        // connection left behind is removed over a new one.
        var leftover = new StrongBox<string?>();
        var written = await RunAsync(
            target, connection => Write(connection, target, path, content, overwrite, leftover, cancellationToken), keepConnection: false, cancellationToken, repeatable: false).ConfigureAwait(false);
        if (leftover.Value is { } temporary)
        {
            await RemoveLeftoverAsync(target, temporary).ConfigureAwait(false);
        }

        return written.IsSuccess ? Result.Success() : written.Error;
    }

    private async Task RemoveLeftoverAsync(Target target, string temporary)
    {
        try
        {
            await RunAsync(target, connection => DeleteFile(connection, temporary), keepConnection: false, CancellationToken.None, repeatable: false).ConfigureAwait(false);
        }
        catch (IOException)
        {
            // The write has failed already and says why; a temporary file that stays is harmless.
        }
    }

    private static Result<bool> DeleteFile(SmbConnection connection, string sharePath)
    {
        if (connection.OpenHandle(sharePath, AccessMask.DELETE | AccessMask.SYNCHRONIZE, CreateOptions.FILE_NON_DIRECTORY_FILE, out var handle) != NTStatus.STATUS_SUCCESS)
        {
            return false;
        }

        try
        {
            return connection.DeleteOnClose(handle!) == NTStatus.STATUS_SUCCESS;
        }
        finally
        {
            connection.Close(handle!);
        }
    }

    private static Result<bool> Write(
        SmbConnection connection, Target target, string path, ReadOnlyMemory<byte> content, bool overwrite, StrongBox<string?> leftover, CancellationToken cancellationToken)
    {
        // The root's own folder is never created: a share without it is offline, as for reading.
        if (!RootExists(connection, target))
        {
            return StorageErrors.Offline("The folder of the root does not exist on the share.");
        }

        var folder = StoragePath.Root;
        var segments = path.Split(StoragePath.Separator);
        foreach (var name in segments.AsSpan(0, segments.Length - 1))
        {
            folder = StoragePath.Combine(folder, name);
            var made = connection.CreateFolder(target.Location.ToSharePath(folder));
            if (made != NTStatus.STATUS_SUCCESS)
            {
                return made is NTStatus.STATUS_NOT_A_DIRECTORY or NTStatus.STATUS_OBJECT_NAME_COLLISION
                    ? StorageErrors.NotADirectory
                    : WriteFailure(connection, target, made);
            }
        }

        // A file that is there is found before the upload, not after it.
        if (!overwrite && OpenForExistence(connection, target.SharePath, out var existing))
        {
            connection.Close(existing!);
            return IsFolder(connection, target.SharePath) ? StorageErrors.NotAFile : StorageErrors.AlreadyExists;
        }

        var temporary = target.Location.ToSharePath(StoragePath.Combine(folder, $".stratos-{Guid.NewGuid():N}.tmp"));
        var status = connection.CreateNewFile(temporary, out var handle);
        if (status != NTStatus.STATUS_SUCCESS)
        {
            return WriteFailure(connection, target, status);
        }

        leftover.Value = temporary;

        var renamed = false;
        try
        {
            for (var offset = 0; offset < content.Length;)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var chunk = content.Slice(offset, Math.Min(connection.MaxWriteSize, content.Length - offset)).ToArray();
                status = connection.Write(handle!, offset, chunk, out var count);
                if (status != NTStatus.STATUS_SUCCESS || count <= 0)
                {
                    return WriteFailure(connection, target, status);
                }

                offset += count;
            }

            status = connection.Flush(handle!);
            if (status != NTStatus.STATUS_SUCCESS)
            {
                return WriteFailure(connection, target, status);
            }

            status = connection.Rename(handle!, target.SharePath, overwrite);
            if (status != NTStatus.STATUS_SUCCESS)
            {
                // A server refuses to put a file over a folder in more than one way, so the folder is looked for.
                return IsFolder(connection, target.SharePath) ? StorageErrors.NotAFile
                    : status == NTStatus.STATUS_OBJECT_NAME_COLLISION ? StorageErrors.AlreadyExists
                    : WriteFailure(connection, target, status);
            }

            renamed = true;
            leftover.Value = null;
            return true;
        }
        finally
        {
            try
            {
                if (!renamed)
                {
                    connection.DeleteOnClose(handle!);
                }

                connection.Close(handle!);
                leftover.Value = renamed || !connection.IsBroken ? null : temporary;
            }
            catch (SmbConnectionLostException)
            {
                // The connection went; the caller removes the temporary file over a new one.
            }
        }
    }

    private static bool OpenForExistence(SmbConnection connection, string sharePath, out object? handle) =>
        connection.OpenHandle(sharePath, ReadAttributes, 0, out handle) == NTStatus.STATUS_SUCCESS;

    private static bool IsFolder(SmbConnection connection, string sharePath)
    {
        if (connection.OpenHandle(sharePath, ReadAttributes, CreateOptions.FILE_DIRECTORY_FILE, out var handle) != NTStatus.STATUS_SUCCESS)
        {
            return false;
        }

        connection.Close(handle!);
        return true;
    }

    private static Error WriteFailure(SmbConnection connection, Target target, NTStatus status) =>
        KnownWriteError(status) ?? Failure(connection, target, status);

    // What a refused write means, for the statuses that need nothing of the connection.
    internal static Error? KnownWriteError(NTStatus status) => status switch
    {
        // Another program holds the file: it lets go, so this is not a reason to give up on the library.
        NTStatus.STATUS_SHARING_VIOLATION => StorageErrors.InUse,
        NTStatus.STATUS_ACCESS_DENIED
            or NTStatus.STATUS_PRIVILEGE_NOT_HELD
            or NTStatus.STATUS_MEDIA_WRITE_PROTECTED => StorageErrors.NotWritable,
        _ => null,
    };
}
