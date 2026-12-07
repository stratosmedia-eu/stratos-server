// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;

namespace Stratos.Core.Subtitles;

/// <summary>
/// How <see cref="ExternalSubtitle.Path"/> names a file in the server's data folder (<see cref="IDownloadedSubtitleFiles"/>)
/// instead of one below the item's root: a backslash, then the file name.
/// </summary>
/// <remarks>
/// A path below a root never holds a backslash (<see cref="StoragePath"/>), so the two cannot be taken for each other, and
/// code that treats every path as one below a root refuses this one.
/// </remarks>
public static class DownloadedSubtitlePath
{
    private const char Marker = '\\';

    /// <summary>Makes the path of a file in the data folder.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>The path to store.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is not a plain file name.</exception>
    public static string For(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return StoragePath.IsValidName(name) ? Marker + name : throw new ArgumentException("A downloaded subtitle needs a plain file name.", nameof(name));
    }

    /// <summary>Tells whether a stored path names a file in the data folder.</summary>
    /// <param name="path">The stored path.</param>
    /// <param name="name">The file name, when it does.</param>
    /// <returns><c>true</c> for a path <see cref="For"/> made.</returns>
    public static bool TryGetName(string path, out string name)
    {
        ArgumentNullException.ThrowIfNull(path);
        name = path.Length > 1 && path[0] == Marker && StoragePath.IsValidName(path.AsSpan(1)) ? path[1..] : string.Empty;
        return name.Length > 0;
    }
}
