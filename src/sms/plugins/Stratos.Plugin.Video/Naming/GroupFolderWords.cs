// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Video.Naming;

/// <summary>
/// Folder names that people use to sort films without naming one: a language, a quality, a genre, an audience
/// (<c>English</c>, <c>4K</c>, <c>Animated</c>, <c>Kids</c>). A folder with such a name holds films; it is never
/// a film's title (ORG-03).
/// </summary>
internal static class GroupFolderWords
{
    // Names of the root of a library, not worth keeping as a tag.
    private static readonly HashSet<string> _containerWords = Fold(
        "Movies", "Movie", "Films", "Film", "Video", "Videos", "Filmovi", "Filme", "Peliculas", "Films HD");

    private static readonly HashSet<string> _groupWords = Fold(
        // languages (English and the local name)
        "English", "Korean", "Japanese", "Chinese", "Hindi", "German", "Deutsch", "French", "Francais", "Spanish", "Espanol",
        "Italian", "Italiano", "Russian", "Turkish", "Croatian", "Hrvatski", "Serbian", "Polish", "Dutch", "Swedish",
        "Danish", "Norwegian", "Finnish", "Portuguese", "Thai", "Arabic", "Foreign", "Subbed", "Dubbed",
        // quality
        "4K", "UHD", "2160p", "1080p", "720p", "HD", "SD", "3D", "Remux", "BluRay", "Blu-Ray",
        // audience and kind
        "Kids", "Children", "Family", "Animated", "Animation", "Cartoons", "Anime", "Documentaries", "Documentary", "Classics",
        "Christmas", "Holiday", "Favorites", "Favourites", "Watched", "Unwatched", "New", "Collections",
        // genres
        "Action", "Adventure", "Comedy", "Drama", "Horror", "Thriller", "Romance", "Sci-Fi", "SciFi", "Fantasy", "Western",
        "Crime", "Mystery", "War", "Musical", "Biography");

    /// <summary>Tells whether a folder name (id tags and year already removed) is a known grouping word.</summary>
    /// <param name="name">The folder name.</param>
    /// <returns><c>true</c> for <c>English</c>, <c>4K</c>, <c>Kids</c> and the like, in any letter case.</returns>
    public static bool IsGroupWord(string name) => _groupWords.Contains(Fold1(name)) || _containerWords.Contains(Fold1(name));

    /// <summary>Tells whether a folder name only names the library's kind of content (<c>Movies</c>), which is no tag.</summary>
    /// <param name="name">The folder name.</param>
    /// <returns><c>true</c> for <c>Movies</c>, <c>Films</c> and the like.</returns>
    public static bool IsContainerWord(string name) => _containerWords.Contains(Fold1(name));

    private static HashSet<string> Fold(params string[] words) => new(words.Select(Fold1), StringComparer.Ordinal);

    // Letters and digits only, upper case: "Sci-Fi", "sci fi" and "SciFi" are one word.
    private static string Fold1(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToUpperInvariant();
}
