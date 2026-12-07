// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Photos.Scanning;

/// <summary>The files a photo library holds, by extension: pictures and the videos phones and cameras take.</summary>
public static class PhotoFileTypes
{
    private static readonly HashSet<string> _pictures = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".heic", ".heif", ".png", ".webp" };
    private static readonly HashSet<string> _videos = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mov", ".m4v", ".3gp" };

    /// <summary>Tells whether a file is a picture.</summary>
    /// <param name="path">The file's path or name.</param>
    /// <returns><c>true</c> for a known picture extension.</returns>
    public static bool IsPicture(string path) => _pictures.Contains(Path.GetExtension(path));

    /// <summary>Tells whether a file is a video taken with a camera or phone.</summary>
    /// <param name="path">The file's path or name.</param>
    /// <returns><c>true</c> for a known video extension.</returns>
    public static bool IsVideo(string path) => _videos.Contains(Path.GetExtension(path));

    /// <summary>Tells whether a file belongs in a photo library.</summary>
    /// <param name="path">The file's path or name.</param>
    /// <returns><c>true</c> for a picture or a video.</returns>
    public static bool IsPhotoFile(string path) => IsPicture(path) || IsVideo(path);
}
