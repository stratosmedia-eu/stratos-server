// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Comics.Model;

/// <summary>The kind of file a comic is, by its extension. Stored in lower case. The archive inside is found by its content.</summary>
public enum ComicFormat
{
    /// <summary>A ZIP archive of images (<c>.cbz</c>).</summary>
    Cbz,

    /// <summary>A RAR archive of images (<c>.cbr</c>).</summary>
    Cbr,

    /// <summary>A 7-Zip archive of images (<c>.cb7</c>).</summary>
    Cb7,

    /// <summary>A TAR archive of images (<c>.cbt</c>).</summary>
    Cbt,

    /// <summary>A PDF (pages are not read yet).</summary>
    Pdf,
}
