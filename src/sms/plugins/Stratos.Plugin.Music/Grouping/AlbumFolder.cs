// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.RegularExpressions;
using Stratos.Plugin.Music.Model;

namespace Stratos.Plugin.Music.Grouping;

/// <summary>
/// What the folders above a track say about its album, for files whose tags say nothing: <c>Artist/Album (1999)/CD2/03.flac</c>
/// is disc 2 of "Album" (1999) by "Artist". A disc folder (<c>CD2</c>, <c>Disc 2</c>) belongs to the album above it.
/// </summary>
/// <param name="Path">The album's folder below the root (<c>Artist/Album (1999)</c>); empty for a track in the root itself.</param>
/// <param name="Title">The album title the folder name gives, or <c>null</c> for a track in the root.</param>
/// <param name="Artist">The artist the folders give ("Artist - Album", or the folder above the album), or <c>null</c>.</param>
/// <param name="Year">A year in the folder name, or <c>null</c>.</param>
/// <param name="DiscNumber">The disc a disc folder names, or <c>null</c>.</param>
public sealed partial record AlbumFolder(string Path, string? Title, string? Artist, int? Year, int? DiscNumber)
{
    /// <summary>Reads the folders above a track.</summary>
    /// <param name="trackPath">The track's path below its root, '/' between segments.</param>
    /// <returns>What the folders say.</returns>
    public static AlbumFolder Parse(string trackPath)
    {
        ArgumentNullException.ThrowIfNull(trackPath);
        var folders = trackPath.Split('/')[..^1];
        int? disc = null;
        if (folders.Length > 0 && DiscFolder().Match(folders[^1]) is { Success: true } discMatch)
        {
            disc = int.Parse(discMatch.Groups["disc"].Value, CultureInfo.InvariantCulture) is var number and >= 1 ? number : null;
            folders = folders[..^1];
        }

        if (folders.Length == 0)
        {
            return new(string.Empty, null, null, null, disc);
        }

        var name = folders[^1];
        int? year = null;
        if (YearInName().Match(name) is { Success: true } yearMatch)
        {
            year = int.Parse(yearMatch.Groups["year"].Value, CultureInfo.InvariantCulture);
            name = name.Remove(yearMatch.Index, yearMatch.Length);
        }

        string? artist = null;
        var dash = name.IndexOf(" - ", StringComparison.Ordinal);
        if (dash > 0)
        {
            artist = MusicText.Clean(name[..dash]);
            name = name[(dash + 3)..];
        }

        artist ??= folders.Length > 1 ? MusicText.Clean(folders[^2]) : null;
        return new(string.Join('/', folders), MusicText.Clean(name) ?? MusicText.Clean(folders[^1]), artist, year, disc);
    }

    [GeneratedRegex(@"^(?:cd|disc|disk|part)\s*[-_.]?\s*(?<disc>[0-9]{1,2})$", RegexOptions.IgnoreCase)]
    private static partial Regex DiscFolder();

    // "(1999)", "[1999]" anywhere, or "1999 - " in front.
    [GeneratedRegex(@"\s*[\(\[](?<year>(?:19|20)[0-9]{2})[\)\]]\s*|^(?<year>(?:19|20)[0-9]{2})\s+-\s+")]
    private static partial Regex YearInName();
}
