// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Tags;

/// <summary>Hands TagLib# a stream the caller owns, read-only: TagLib# never closes it and never writes.</summary>
/// <param name="name">The file's name, for its format.</param>
/// <param name="stream">The open, seekable stream.</param>
internal sealed class StreamFileAbstraction(string name, Stream stream) : TagLib.File.IFileAbstraction
{
    /// <inheritdoc/>
    public string Name { get; } = name;

    /// <inheritdoc/>
    public Stream ReadStream { get; } = stream;

    /// <inheritdoc/>
    /// <exception cref="NotSupportedException">Always: tags are never written.</exception>
    public Stream WriteStream => throw new NotSupportedException("Stratos reads tags; it never writes them.");

    /// <inheritdoc/>
    public void CloseStream(Stream stream)
    {
        // The caller owns the stream and closes it.
    }
}
