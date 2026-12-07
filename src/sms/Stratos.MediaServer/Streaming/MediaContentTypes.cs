// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.StaticFiles;

namespace Stratos.MediaServer.Streaming;

/// <summary>The media type of a library file, from its extension, for the <c>Content-Type</c> of a direct-play response.</summary>
/// <remarks>
/// Media containers first, by the names players expect (Tizen's AVPlay and ExoPlayer look at it for Matroska and MPEG-TS);
/// anything else by ASP.NET's own table, and <c>application/octet-stream</c> when that does not know it either.
/// </remarks>
internal static class MediaContentTypes
{
    /// <summary>The type of a file nobody knows.</summary>
    public const string Unknown = "application/octet-stream";

    private static readonly FileExtensionContentTypeProvider _fallback = new();

    private static readonly Dictionary<string, string> _media = new(StringComparer.OrdinalIgnoreCase)
    {
        [".mkv"] = "video/x-matroska",
        [".mk3d"] = "video/x-matroska",
        [".webm"] = "video/webm",
        [".mp4"] = "video/mp4",
        [".m4v"] = "video/mp4",
        [".mov"] = "video/quicktime",
        [".avi"] = "video/x-msvideo",
        [".wmv"] = "video/x-ms-wmv",
        [".asf"] = "video/x-ms-asf",
        [".flv"] = "video/x-flv",
        [".ts"] = "video/mp2t",
        [".m2ts"] = "video/mp2t",
        [".mts"] = "video/mp2t",
        [".mpg"] = "video/mpeg",
        [".mpeg"] = "video/mpeg",
        [".vob"] = "video/mpeg",
        [".ogv"] = "video/ogg",
        [".3gp"] = "video/3gpp",
        [".mka"] = "audio/x-matroska",
        [".mp3"] = "audio/mpeg",
        [".flac"] = "audio/flac",
        [".m4a"] = "audio/mp4",
        [".m4b"] = "audio/mp4",
        [".aac"] = "audio/aac",
        [".ogg"] = "audio/ogg",
        [".oga"] = "audio/ogg",
        [".opus"] = "audio/ogg",
        [".wav"] = "audio/wav",
        [".wma"] = "audio/x-ms-wma",
        [".aif"] = "audio/aiff",
        [".aiff"] = "audio/aiff",
    };

    /// <summary>Gets the media type of a file.</summary>
    /// <param name="fileName">The name of the file, or a path ending in it.</param>
    /// <returns>Its media type.</returns>
    public static string For(string fileName)
    {
        var extension = Path.GetExtension(fileName);
        return _media.TryGetValue(extension, out var known) ? known
            : _fallback.TryGetContentType(fileName, out var other) ? other
            : Unknown;
    }
}
