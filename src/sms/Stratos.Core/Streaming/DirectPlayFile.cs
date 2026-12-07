// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Streaming;

/// <summary>
/// The original file of an item, ready to be sent as it is (direct play): either a path on this server, which the host
/// hands to the web server (zero copy), or an open stream from the storage provider. Exactly one of the two is set.
/// </summary>
/// <remarks>The caller disposes it, which closes the stream; nothing else holds on to it.</remarks>
public sealed class DirectPlayFile : IAsyncDisposable
{
    private DirectPlayFile(string fileName, string contentType, long length, DateTimeOffset lastModified, string? physicalPath, Stream? stream)
    {
        FileName = fileName;
        ContentType = contentType;
        Length = length;
        LastModified = lastModified;
        PhysicalPath = physicalPath;
        Stream = stream;
    }

    /// <summary>Gets the name of the file, without its folders.</summary>
    public string FileName { get; }

    /// <summary>Gets the media type of the file (<c>video/x-matroska</c>).</summary>
    public string ContentType { get; }

    /// <summary>Gets the size in bytes.</summary>
    public long Length { get; }

    /// <summary>Gets when the file last changed.</summary>
    public DateTimeOffset LastModified { get; }

    /// <summary>Gets the path on this server of a file on a local root; it passed the path guard. <see langword="null"/> otherwise.</summary>
    public string? PhysicalPath { get; }

    /// <summary>Gets the readable, seekable stream of a file on any other root; <see langword="null"/> for a local file.</summary>
    public Stream? Stream { get; }

    /// <summary>Creates the file of a local root.</summary>
    /// <param name="fileName">The name of the file.</param>
    /// <param name="contentType">Its media type.</param>
    /// <param name="length">Its size in bytes.</param>
    /// <param name="lastModified">When it last changed.</param>
    /// <param name="physicalPath">Its path on this server, already checked by the path guard.</param>
    /// <returns>The file.</returns>
    public static DirectPlayFile FromPath(string fileName, string contentType, long length, DateTimeOffset lastModified, string physicalPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(physicalPath);
        return new(fileName, contentType, length, lastModified, physicalPath, null);
    }

    /// <summary>Creates the file of a root that is read through its storage provider.</summary>
    /// <param name="fileName">The name of the file.</param>
    /// <param name="contentType">Its media type.</param>
    /// <param name="lastModified">When it last changed.</param>
    /// <param name="stream">The open stream; its length is the size of the file. The new instance owns it.</param>
    /// <returns>The file.</returns>
    public static DirectPlayFile FromStream(string fileName, string contentType, DateTimeOffset lastModified, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return new(fileName, contentType, stream.Length, lastModified, null, stream);
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => Stream?.DisposeAsync() ?? ValueTask.CompletedTask;
}
