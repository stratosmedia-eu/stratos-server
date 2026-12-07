// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Storage;

/// <summary>
/// Writes files into one kind of root: the write side of a storage provider (D-11). Reading stays with
/// <see cref="IStorageProvider"/>, so only code that puts something into a library asks for this.
/// </summary>
/// <remarks>
/// Paths follow the rules of <see cref="IStorageProvider"/>: relative to the root (<see cref="StoragePath"/>), never outside it,
/// and an unreachable root is <see cref="StorageErrors.Offline(string)"/>. Every writer passes the same contract test suite
/// (<c>StorageWriterContract</c>).
/// </remarks>
public interface IStorageWriter
{
    /// <summary>Gets the kind of root this writer writes.</summary>
    StorageKind Kind { get; }

    /// <summary>
    /// Writes one whole file. The folders on the way are created when they are missing. The content goes into a temporary file
    /// beside the target, which then takes the target's name, so a reader sees the old file, none, or the whole new one.
    /// </summary>
    /// <param name="root">The root to write. Its kind is <see cref="Kind"/>.</param>
    /// <param name="path">The file, relative to the root.</param>
    /// <param name="content">The whole content.</param>
    /// <param name="overwrite">Whether a file that is already there is replaced; without it that file stays as it is.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// Success. Otherwise <see cref="StorageErrors.AlreadyExists"/>, <see cref="StorageErrors.NotWritable"/> (a read-only share
    /// or folder, or missing permission), <see cref="StorageErrors.NotAFile"/> (the path is a folder, or the root),
    /// <see cref="StorageErrors.NotADirectory"/> (a folder on the way is a file), <see cref="StorageErrors.NotFound"/> (a link
    /// on the way leads out of the root or nowhere), <see cref="StorageErrors.PathInvalid"/>,
    /// <see cref="StorageErrors.Offline(string)"/>, or <see cref="StorageErrors.CredentialsRejected"/>.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when the kind of <paramref name="root"/> is not <see cref="Kind"/>.</exception>
    /// <exception cref="IOException">Thrown for a failure of the storage itself, such as a full disk.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<Result> WriteFileAsync(StorageRoot root, string path, ReadOnlyMemory<byte> content, bool overwrite = false, CancellationToken cancellationToken = default);
}
