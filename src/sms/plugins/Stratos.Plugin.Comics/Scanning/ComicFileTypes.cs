// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Comics.Model;

namespace Stratos.Plugin.Comics.Scanning;

/// <summary>The files a comics library holds, by extension.</summary>
public static class ComicFileTypes
{
    /// <summary>Gets the format of a file from its name.</summary>
    /// <param name="path">The file's path or name.</param>
    /// <returns>The format, or <c>null</c> when the file is not a comic.</returns>
    public static ComicFormat? GetFormat(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Path.GetExtension(path).ToUpperInvariant() switch
        {
            ".CBZ" => ComicFormat.Cbz,
            ".CBR" => ComicFormat.Cbr,
            ".CB7" => ComicFormat.Cb7,
            ".CBT" => ComicFormat.Cbt,
            ".PDF" => ComicFormat.Pdf,
            _ => null,
        };
    }
}
