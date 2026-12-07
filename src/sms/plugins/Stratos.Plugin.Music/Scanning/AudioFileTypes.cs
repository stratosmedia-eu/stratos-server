// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Frozen;

namespace Stratos.Plugin.Music.Scanning;

/// <summary>The audio files a music library holds, by extension, with the MIME type the tag reader picks its format by.</summary>
/// <remarks><c>.m4b</c> is not here: it is an audiobook (the Audiobooks plugin).</remarks>
public static class AudioFileTypes
{
    private static readonly FrozenDictionary<string, string> _mimeTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".mp3"] = "taglib/mp3",
        [".flac"] = "taglib/flac",
        [".m4a"] = "taglib/m4a",
        [".mp4"] = "taglib/m4a",
        [".ogg"] = "taglib/ogg",
        [".oga"] = "taglib/oga",
        [".opus"] = "taglib/opus",
        [".wav"] = "taglib/wav",
        [".aif"] = "taglib/aif",
        [".aiff"] = "taglib/aiff",
        [".wma"] = "taglib/wma",
        [".ape"] = "taglib/ape",
        [".wv"] = "taglib/wv",
        [".mpc"] = "taglib/mpc",
        [".dsf"] = "taglib/dsf",
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>Tells whether a file is an audio file of a music library.</summary>
    /// <param name="path">The file's path or name.</param>
    /// <returns><c>true</c> for a known audio extension.</returns>
    public static bool IsAudioFile(string path) => GetMimeType(path) is not null;

    /// <summary>Gets the MIME type the tag reader knows a file's format by.</summary>
    /// <param name="path">The file's path or name.</param>
    /// <returns>The type, or <c>null</c> when the extension is not an audio file's.</returns>
    public static string? GetMimeType(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _mimeTypes.GetValueOrDefault(Path.GetExtension(path));
    }
}
