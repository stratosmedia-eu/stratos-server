// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Items.Images;

/// <summary>
/// Reads a picture out of a media file, for an <see cref="ImageSource.Embedded"/> image. A domain provider registers one
/// for the files it knows (the music plugin: covers in audio files).
/// </summary>
public interface IEmbeddedImageReader
{
    /// <summary>Tells whether this reader knows files of a kind, by their name.</summary>
    /// <param name="path">The file's path or name.</param>
    /// <returns><c>true</c> when <see cref="ReadAsync"/> may be asked for the file.</returns>
    bool CanRead(string path);

    /// <summary>Reads the picture out of a file: the front cover when the file has several, else the first.</summary>
    /// <param name="file">The file, open for reading and seekable.</param>
    /// <param name="path">The file's path, for its type.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The picture's bytes as stored in the file, or <see cref="ImageErrors.NotFound"/> when it holds none.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<Result<byte[]>> ReadAsync(Stream file, string path, CancellationToken cancellationToken = default);
}
