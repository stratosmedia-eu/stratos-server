// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Tags;

/// <summary>Reads the tags of an audio file.</summary>
public interface ITagReader
{
    /// <summary>Reads the tags of a file.</summary>
    /// <param name="file">The file, open for reading and seekable.</param>
    /// <param name="path">The file's path, for its format.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The tags; <see cref="AudioTags.Empty"/> when the file has none or they cannot be read.</returns>
    /// <exception cref="IOException">Thrown when the file cannot be read (the share went away); the caller retries later.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<AudioTags> ReadAsync(Stream file, string path, CancellationToken cancellationToken = default);
}
