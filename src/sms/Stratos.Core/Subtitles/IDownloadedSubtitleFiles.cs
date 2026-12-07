// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Subtitles;

/// <summary>The downloaded subtitles in the server's data folder, one folder per item (BAB-02.2).</summary>
public interface IDownloadedSubtitleFiles
{
    /// <summary>Writes a new file of an item; a file that is there is never replaced.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="name">The file name, without a folder.</param>
    /// <param name="content">The whole content.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The file as stored, or <see cref="Storage.StorageErrors.AlreadyExists"/>.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is not a plain file name.</exception>
    /// <exception cref="IOException">Thrown when the data folder cannot be written.</exception>
    Task<Result<DownloadedSubtitleFile>> WriteAsync(Guid itemId, string name, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default);

    /// <summary>Lists the files of an item, ordered by name.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The files; empty when there are none.</returns>
    Task<IReadOnlyList<DownloadedSubtitleFile>> ListAsync(Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>Opens one file of an item for reading.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="name">The file name, without a folder.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The stream, which the caller disposes, or <see cref="Storage.StorageErrors.NotFound"/>.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is not a plain file name.</exception>
    Task<Result<Stream>> OpenReadAsync(Guid itemId, string name, CancellationToken cancellationToken = default);
}
