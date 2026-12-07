// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Items.Images;

/// <summary>Where the original of an item's image lies.</summary>
public enum ImageSource
{
    /// <summary>A file in a library root, read through the storage provider of the root.</summary>
    Local,

    /// <summary>A file at an outside service (TMDb), downloaded once and kept in the cache directory.</summary>
    Remote,

    /// <summary>
    /// A picture inside a media file in a library root (an album cover in a FLAC or MP3 file): the location is that
    /// file, and an <see cref="IEmbeddedImageReader"/> reads the picture out of it (MUS-02).
    /// </summary>
    Embedded,

    /// <summary>
    /// A picture a person uploaded for a collection (COLL-05): a file in the server's data directory
    /// (<c>collection-artwork/&lt;collection&gt;/&lt;tag&gt;.&lt;extension&gt;</c>), never in a library root.
    /// </summary>
    Uploaded,
}
