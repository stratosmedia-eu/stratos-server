// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Ebooks.Model;

namespace Stratos.Plugin.Ebooks.Scanning;

/// <summary>The files an ebook library holds, by extension.</summary>
public static class EbookFileTypes
{
    /// <summary>Gets the format of a file from its name.</summary>
    /// <param name="path">The file's path or name.</param>
    /// <returns>The format, or <c>null</c> when the file is not an ebook.</returns>
    public static BookFormat? GetFormat(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var extension = Path.GetExtension(path);
        return extension.Equals(".epub", StringComparison.OrdinalIgnoreCase) || extension.Equals(".kepub", StringComparison.OrdinalIgnoreCase) ? BookFormat.Epub
            : extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase) ? BookFormat.Pdf
            : null;
    }
}
