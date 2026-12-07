// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Frozen;

namespace Stratos.Plugin.Audiobooks.Scanning;

/// <summary>The files an audiobook library holds, by extension.</summary>
public static class AudiobookFileTypes
{
    private static readonly FrozenSet<string> _extensions = new[]
    {
        ".m4b", ".m4a", ".mp4", ".mp3", ".aac", ".flac", ".ogg", ".oga", ".opus", ".wma", ".wav",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Tells whether a file is an audio file of an audiobook library.</summary>
    /// <param name="path">The file's path or name.</param>
    /// <returns><c>true</c> for a known extension.</returns>
    public static bool IsAudioFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _extensions.Contains(Path.GetExtension(path));
    }
}
