// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using SMBLibrary;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Sdk.Libraries;

namespace Stratos.Storage.Smb;

/// <summary>
/// Reads roots on SMB shares directly: the server connects to the share itself, nothing is mounted
/// (<see cref="StorageKind.Smb"/>, DECISIONS.md D-11). SMB2 and SMB3 only, never SMB1.
/// </summary>
/// <remarks>
/// <para>
/// <b>Location.</b> <c>smb://host/share</c> or <c>smb://host/share/folder/…</c>, with an optional port.
/// A root with <see cref="StorageRoot.Credentials"/> logs on as that user (NTLMv2). A root without them is
/// read as guest, which is how many home NAS shares are set up.
/// </para>
/// <para>
/// <b>Offline.</b> A server that does not answer, a share that does not exist, and a root folder that is
/// missing on the share are all <see cref="StorageErrors.Offline(string)"/>. A refused logon is
/// <see cref="StorageErrors.CredentialsRejected"/>. After such a failure the share is left alone for a
/// growing pause (2 s up to 60 s) and every call in that pause returns the same error at once.
/// </para>
/// <para>
/// <b>Paths.</b> On top of <see cref="StoragePath"/>, a path must not contain <c>&lt; &gt; : " | ? *</c>:
/// no alternate data streams and no wildcards. Entries with such names are not listed. Links are resolved
/// by the server, which decides whether they may leave the share.
/// </para>
/// <para>
/// <b>Connections.</b> Each operation in flight and each open stream has a connection of its own from a
/// pool per share (the SMB client is not safe for concurrent requests). The client's calls block, so
/// they run on the thread pool; cancellation takes effect between requests, not during one.
/// </para>
/// </remarks>
public sealed partial class SmbStorageProvider : IStorageProvider, IDisposable
{
    private const AccessMask ReadAttributes = (AccessMask)FileAccessMask.FILE_READ_ATTRIBUTES;

    private readonly SmbStorageOptions _options;
    private readonly SmbConnectionPool _pool;

    /// <summary>Creates the provider.</summary>
    /// <param name="options">The limits and timeouts.</param>
    /// <param name="timeProvider">The clock for idle connections and backoff.</param>
    /// <param name="logger">Where a full connection pool is reported; <c>null</c> for none.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> or <paramref name="timeProvider"/> is <c>null</c>.</exception>
    public SmbStorageProvider(SmbStorageOptions options, TimeProvider timeProvider, Microsoft.Extensions.Logging.ILogger<SmbStorageProvider>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);
        _options = options;
        _pool = new SmbConnectionPool(options, timeProvider, logger);
    }

    /// <inheritdoc/>
    public StorageKind Kind => StorageKind.Smb;

    /// <summary>Gets the connection pool, which the watcher takes its own connections from (NSRC-06).</summary>
    internal SmbConnectionPool Pool => _pool;

    /// <summary>Gets the options the provider was created with.</summary>
    internal SmbStorageOptions Options => _options;

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<StorageEntry>>> ListAsync(StorageRoot root, string path, CancellationToken cancellationToken = default)
    {
        var target = Target.Resolve(root, path);
        return target.Error is { } error
            ? Task.FromResult(Result.Failure<IReadOnlyList<StorageEntry>>(error))
            : RunAsync(target, connection => List(connection, target, path, cancellationToken), keepConnection: false, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<Result<StorageEntry>> StatAsync(StorageRoot root, string path, CancellationToken cancellationToken = default)
    {
        var target = Target.Resolve(root, path);
        return target.Error is { } error
            ? Task.FromResult(Result.Failure<StorageEntry>(error))
            : RunAsync(target, connection => Stat(connection, target, path), keepConnection: false, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<Result<Stream>> OpenReadAsync(StorageRoot root, string path, CancellationToken cancellationToken = default)
    {
        var target = Target.Resolve(root, path);
        return target.Error is { } error
            ? Task.FromResult(Result.Failure<Stream>(error))
            : RunAsync(target, connection => Open(connection, target), keepConnection: true, cancellationToken);
    }

    /// <summary>Closes the unused connections. Streams that are still open close theirs when they are disposed.</summary>
    public void Dispose() => _pool.Dispose();

    /// <summary>
    /// Runs one operation on a rented connection. A connection from the pool may have gone stale (the NAS
    /// restarted, the server closed an idle session); the operation then runs once more on a new one.
    /// </summary>
    /// <remarks>
    /// An operation that is not <paramref name="repeatable"/> (a write: the first attempt may have been done already when the
    /// connection ended) gets a new connection at once, which cannot be stale, and is never run again.
    /// </remarks>
    private async Task<Result<T>> RunAsync<T>(
        Target target, Func<SmbConnection, Result<T>> operation, bool keepConnection, CancellationToken cancellationToken, bool repeatable = true)
    {
        for (var attempt = 0; ; attempt++)
        {
            var rented = await _pool.RentAsync(target.Key, forceNew: attempt > 0 || !repeatable, cancellationToken).ConfigureAwait(false);
            if (rented.IsFailure)
            {
                return rented.Error;
            }

            var connection = rented.Value;
            var wasNew = connection.IsNew;
            var kept = false;
            try
            {
                var result = await Task.Run(() => operation(connection), cancellationToken).ConfigureAwait(false);
                kept = keepConnection && result.IsSuccess;
                return result;
            }
            catch (SmbConnectionLostException) when (repeatable && attempt == 0 && !wasNew)
            {
                // Stale: try again on a new connection.
            }
            catch (SmbConnectionLostException)
            {
                return StorageErrors.Offline("The connection to the server ended.");
            }
            finally
            {
                if (!kept)
                {
                    _pool.Return(connection);
                }
            }
        }
    }

    private static Result<IReadOnlyList<StorageEntry>> List(SmbConnection connection, Target target, string path, CancellationToken cancellationToken)
    {
        var status = connection.OpenHandle(target.SharePath, AccessMask.GENERIC_READ, CreateOptions.FILE_DIRECTORY_FILE, out var handle);
        if (status != NTStatus.STATUS_SUCCESS)
        {
            return status == NTStatus.STATUS_NOT_A_DIRECTORY ? StorageErrors.NotADirectory : Failure(connection, target, status);
        }

        try
        {
            status = connection.QueryDirectory(handle!, out var listed);
            if (status is not (NTStatus.STATUS_NO_MORE_FILES or NTStatus.STATUS_SUCCESS))
            {
                return Failure(connection, target, status);
            }

            var entries = new List<StorageEntry>(listed.Count);
            foreach (var item in listed)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (SmbLocation.IsValidName(item.FileName))
                {
                    var isDirectory = item.FileAttributes.HasFlag(SMBLibrary.FileAttributes.Directory);
                    entries.Add(new(StoragePath.Combine(path, item.FileName), isDirectory, isDirectory ? 0 : item.EndOfFile, ToUtc(item.LastWriteTime)));
                }
            }

            entries.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));
            return entries;
        }
        finally
        {
            connection.Close(handle!);
        }
    }

    private static Result<StorageEntry> Stat(SmbConnection connection, Target target, string path)
    {
        var status = connection.OpenHandle(target.SharePath, ReadAttributes, 0, out var handle);
        if (status != NTStatus.STATUS_SUCCESS)
        {
            return Failure(connection, target, status);
        }

        try
        {
            status = connection.QueryInformation(handle!, out var information);
            return status == NTStatus.STATUS_SUCCESS && information is not null
                ? new StorageEntry(path, information.IsDirectory, information.IsDirectory ? 0 : information.EndOfFile, ToUtc(information.LastWriteTime))
                : Failure(connection, target, status);
        }
        finally
        {
            connection.Close(handle!);
        }
    }

    private Result<Stream> Open(SmbConnection connection, Target target)
    {
        const CreateOptions FileOnly = CreateOptions.FILE_NON_DIRECTORY_FILE | CreateOptions.FILE_SYNCHRONOUS_IO_ALERT;
        var status = connection.OpenHandle(target.SharePath, AccessMask.GENERIC_READ | AccessMask.SYNCHRONIZE, FileOnly, out var handle);
        if (status != NTStatus.STATUS_SUCCESS)
        {
            return Failure(connection, target, status);
        }

        var opened = false;
        try
        {
            status = connection.QueryInformation(handle!, out var information);
            if (status != NTStatus.STATUS_SUCCESS || information is null)
            {
                return Failure(connection, target, status);
            }

            opened = true;
            return new SmbReadStream(_pool, connection, handle!, information.EndOfFile, _options.MinReadSize);
        }
        finally
        {
            if (!opened)
            {
                connection.Close(handle!);
            }
        }
    }

    /// <summary>Turns the status of a refused request into the error of the contract.</summary>
    /// <exception cref="IOException">Thrown for a status that is none of the expected answers.</exception>
    private static Error Failure(SmbConnection connection, Target target, NTStatus status) => status switch
    {
        NTStatus.STATUS_OBJECT_NAME_NOT_FOUND
            or NTStatus.STATUS_OBJECT_PATH_NOT_FOUND
            or NTStatus.STATUS_NO_SUCH_FILE
            or NTStatus.STATUS_NOT_FOUND
            or NTStatus.STATUS_NOT_A_DIRECTORY
            or NTStatus.STATUS_DELETE_PENDING => RootExists(connection, target)
                ? StorageErrors.NotFound
                : StorageErrors.Offline("The folder of the root does not exist on the share."),
        NTStatus.STATUS_FILE_IS_A_DIRECTORY => StorageErrors.NotAFile,
        NTStatus.STATUS_ACCESS_DENIED
            or NTStatus.STATUS_SHARING_VIOLATION
            or NTStatus.STATUS_PRIVILEGE_NOT_HELD => StorageErrors.AccessDenied,
        NTStatus.STATUS_OBJECT_NAME_INVALID
            or NTStatus.STATUS_OBJECT_PATH_INVALID
            or NTStatus.STATUS_OBJECT_PATH_SYNTAX_BAD => StorageErrors.PathInvalid,
        _ => throw new IOException($"The SMB server answered {status}."),
    };

    /// <summary>
    /// Tells a missing file from a missing root: a root folder that was renamed or is on a disk that is
    /// not there must not look like an empty library.
    /// </summary>
    private static bool RootExists(SmbConnection connection, Target target)
    {
        if (target.Location.BasePath.Length == 0)
        {
            return true;
        }

        if (target.SharePath == target.Location.BasePath
            || connection.OpenHandle(target.Location.BasePath, ReadAttributes, CreateOptions.FILE_DIRECTORY_FILE, out var handle) != NTStatus.STATUS_SUCCESS)
        {
            return false;
        }

        connection.Close(handle!);
        return true;
    }

    private static DateTimeOffset ToUtc(DateTime? time)
    {
        // SMB times are UTC file times. A server that reports none gets the start of that clock.
        var value = time ?? DateTime.FromFileTimeUtc(0);
        return value.Kind == DateTimeKind.Local
            ? new DateTimeOffset(value.ToUniversalTime(), TimeSpan.Zero)
            : new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc), TimeSpan.Zero);
    }

    /// <summary>A path of a root, resolved to a share and a path on it, or the reason it cannot be.</summary>
    private readonly record struct Target(SmbLocation Location, SmbShareKey Key, string SharePath, Error? Error)
    {
        public static Target Resolve(StorageRoot root, string path)
        {
            ArgumentNullException.ThrowIfNull(root);
            if (root.Kind != StorageKind.Smb)
            {
                throw new ArgumentException($"The SMB storage provider cannot read a root of kind '{root.Kind}'.", nameof(root));
            }

            if (!SmbLocation.IsValidPath(path))
            {
                return new(null!, null!, string.Empty, StorageErrors.PathInvalid);
            }

            return SmbLocation.TryParse(root.Location) is { } location
                ? new(location, SmbShareKey.For(location, root.Credentials), location.ToSharePath(path), null)
                : new(null!, null!, string.Empty, StorageErrors.Offline("The location is not an address of the form smb://host/share/folder."));
        }
    }
}
