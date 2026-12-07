// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Storage;

/// <summary>
/// Lists and reads the files of one kind of root (GLOSSARY: storage provider; DECISIONS.md D-11).
/// </summary>
/// <remarks>
/// <para>
/// Everything that touches library files (scanner, watcher, probe, streaming, image extraction) goes
/// through this interface, never through <c>System.IO</c> on a library path. One provider exists per
/// <see cref="StorageKind"/>; it serves every root of that kind and is safe to call from several threads.
/// </para>
/// <para>
/// A path is relative to the root in the form <see cref="StoragePath"/> describes; the empty path is the
/// root itself. Every method answers a path of another form with <see cref="StorageErrors.PathInvalid"/>,
/// so no caller can reach outside the root.
/// </para>
/// <para>
/// <b>An unreachable root is offline, never empty.</b> When the root cannot be reached (the folder is not
/// mounted, the host does not answer, the share is gone), every method returns
/// <see cref="StorageErrors.Offline(string)"/>; a share that refuses the credentials returns
/// <see cref="StorageErrors.CredentialsRejected"/>. A caller must never read either as "no files"
/// (<see cref="StorageErrors.IsOffline"/> is true for both).
/// </para>
/// <para>Every provider passes the same contract test suite (<c>StorageProviderContract</c>).</para>
/// </remarks>
public interface IStorageProvider
{
    /// <summary>Gets the kind of root this provider reads.</summary>
    StorageKind Kind { get; }

    /// <summary>Lists what one directory contains, without descending into it.</summary>
    /// <param name="root">The root to read. Its kind is <see cref="Kind"/>.</param>
    /// <param name="path">The directory, relative to the root. Empty for the root itself.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The entries, ordered by name (ordinal), hidden ones included; an empty list for an empty directory.
    /// Otherwise <see cref="StorageErrors.Offline(string)"/>, <see cref="StorageErrors.NotFound"/>,
    /// <see cref="StorageErrors.NotADirectory"/>, <see cref="StorageErrors.AccessDenied"/>, or
    /// <see cref="StorageErrors.PathInvalid"/>.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when the kind of <paramref name="root"/> is not <see cref="Kind"/>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<Result<IReadOnlyList<StorageEntry>>> ListAsync(StorageRoot root, string path, CancellationToken cancellationToken = default);

    /// <summary>Reads what exists at one path: a file or a directory, its size, and when it last changed.</summary>
    /// <param name="root">The root to read. Its kind is <see cref="Kind"/>.</param>
    /// <param name="path">The file or directory, relative to the root. Empty for the root itself.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The entry, equal to the one <see cref="ListAsync"/> returns for it. Otherwise
    /// <see cref="StorageErrors.Offline(string)"/>, <see cref="StorageErrors.NotFound"/>,
    /// <see cref="StorageErrors.AccessDenied"/>, or <see cref="StorageErrors.PathInvalid"/>.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when the kind of <paramref name="root"/> is not <see cref="Kind"/>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<Result<StorageEntry>> StatAsync(StorageRoot root, string path, CancellationToken cancellationToken = default);

    /// <summary>Opens a file for reading at any position (range reads).</summary>
    /// <param name="root">The root to read. Its kind is <see cref="Kind"/>.</param>
    /// <param name="path">The file, relative to the root.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// A readable, seekable stream with a known length, positioned at the start. The caller disposes it.
    /// Several streams on one file read independently. Otherwise <see cref="StorageErrors.Offline(string)"/>,
    /// <see cref="StorageErrors.NotFound"/>, <see cref="StorageErrors.NotAFile"/>,
    /// <see cref="StorageErrors.AccessDenied"/>, or <see cref="StorageErrors.PathInvalid"/>.
    /// </returns>
    /// <remarks>
    /// A root that goes away while a stream is open makes the next read throw an <see cref="IOException"/>:
    /// that is an infrastructure failure, not an expected result.
    /// </remarks>
    /// <exception cref="ArgumentException">Thrown when the kind of <paramref name="root"/> is not <see cref="Kind"/>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<Result<Stream>> OpenReadAsync(StorageRoot root, string path, CancellationToken cancellationToken = default);
}
