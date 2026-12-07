// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: single-path parser that composes the adapted pieces; the version rule is adapted from IsEligibleForMultiVersion but reads one path, not a list of files, 2026-10-11.
// Derived from: jellyfin/Emby.Naming/Video/VideoResolver.cs @ 83d0d0e
// Derived from: jellyfin/Emby.Naming/Video/VideoListResolver.cs @ 83d0d0e

using System.Text.RegularExpressions;
using Stratos.Sdk.Items;

namespace Stratos.Plugin.Video.Naming;

/// <summary>
/// Turns the path of a movie file (or movie folder) into a <see cref="ParsedMovie"/>. Pure: it only reads the
/// string. It does not know the library, so it cannot tell a movie from an episode; the caller decides by library kind.
/// </summary>
internal static partial class MovieNameParser
{
    /// <summary>Parses a movie path.</summary>
    /// <param name="relativePath">The path relative to the library root, with <c>/</c> separators.</param>
    /// <param name="isDirectory">Whether the path is a folder (a disc folder such as <c>Movie (2005) (Disc 1)</c>).</param>
    /// <returns>
    /// What the path says, or <c>null</c> when it is not a movie: not a video file, or an extra or sample
    /// (see <see cref="ExtraDetector"/>).
    /// </returns>
    /// <remarks>
    /// Title, year, and ids come from the movie folder when it has a year or an id tag
    /// (<c>Movies/Title (2010)/file.mkv</c>), else from the file name. A file that shares its folder with others
    /// and starts with the folder name carries a version name in the rest of its name
    /// (<c>Title (2010)/Title (2010) - Director's Cut.mkv</c>).
    /// </remarks>
    public static ParsedMovie? Parse(string relativePath, bool isDirectory = false)
    {
        ArgumentNullException.ThrowIfNull(relativePath);

        var segments = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0
            || (!isDirectory && !VideoFileTypes.IsVideoFile(segments[^1]))
            || ExtraDetector.Detect(relativePath, isDirectory) is not null)
        {
            return null;
        }

        var entryName = segments[^1];
        var part = PartParser.TryParse(entryName);
        var baseName = part?.BaseName ?? (isDirectory ? entryName : Path.GetFileNameWithoutExtension(entryName));

        var entry = NameTags.Extract(baseName);
        var entryClean = NameCleaner.Clean(entry.Name);

        var folder = segments.Length > 1 ? NameTags.Extract(segments[^2]) : null;
        var folderClean = folder is null ? (NameAndYear?)null : NameCleaner.Clean(folder.Name);

        // A folder named "English" or "4K" (even "English (2020)") groups films; it is not this film's folder (ORG-03). A folder
        // with an id tag was named on purpose, and a file named like its folder is that folder's film.
        var folderIsGroup = folder is not null
            && folderClean is { } groupCandidate
            && folder.ExternalIds.Values.Count == 0
            && GroupFolderWords.IsGroupWord(groupCandidate.Name)
            && !string.Equals(Fold(groupCandidate.Name), Fold(entryClean.Name), StringComparison.Ordinal);
        if (folderIsGroup)
        {
            folder = null;
            folderClean = null;
        }

        var versionFromName = isDirectory || folder is null ? null : VersionFromName(entry.Name, folder.Name);

        // The folder is authoritative when it was named on purpose (it has a year or an id tag) or when the file
        // is a version of it ("Title - Director's Cut.mkv" in "Title").
        NameAndYear primary = entryClean;
        NameAndYear? secondary = folderClean;
        var primaryIds = entry.ExternalIds;
        ExternalIdsDto? secondaryIds = folder?.ExternalIds;
        if (folder is not null
            && folderClean is { Name.Length: > 0 } preferred
            && (preferred.Year is not null || folder.ExternalIds.Values.Count > 0 || versionFromName is not null))
        {
            primary = preferred;
            secondary = entryClean;
            primaryIds = folder.ExternalIds;
            secondaryIds = entry.ExternalIds;
        }

        var title = primary.Name.Length > 0 ? primary.Name : (secondary?.Name ?? string.Empty);
        if (title.Length == 0)
        {
            return null;
        }

        var year = primary.Year ?? secondary?.Year;
        var ids = MergeIds(primaryIds, secondaryIds);
        var version = entry.Edition ?? folder?.Edition ?? versionFromName;

        // Everything above the movie's own folder groups it ("Korean/Movie (2020)/Movie.mkv", "English/Movie.mkv").
        var groupCount = isDirectory || folder is null ? segments.Length - 1 : segments.Length - 2;
        var groups = segments.Take(Math.Max(groupCount, 0))
            .Select(segment => NameTags.Extract(segment).Name.Trim())
            .Where(name => name.Length > 0 && !GroupFolderWords.IsContainerWord(NameCleaner.Clean(name).Name))
            .ToArray();

        return new ParsedMovie(title, year, ids, part?.Number, version, groups);
    }

    private static string Fold(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToUpperInvariant();

    // "Title (2010) - 1080p" in the folder "Title (2010)" is the version "1080p". The file name must start with
    // the folder name and the rest must look like a flag: "-", "_" or a [bracket], so "Movie 2.mkv" in the
    // folder "M" is not a version. Jellyfin also accepts a dot, but "Arrival.2016.2160p.Blu-Ray" after the folder
    // "Arrival" is release noise, not a name worth showing, so a dot does not start a version here.
    private static string? VersionFromName(string fileName, string folderName)
    {
        if (folderName.Length == 0 || !fileName.StartsWith(folderName, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var rest = fileName[folderName.Length..].Trim();
        var cleaned = NameCleaner.TryCleanString(rest, out var c) ? c.Trim() : rest;
        var isEligible = cleaned.Length == 0
            || cleaned[0] is '-' or '_'
            || BracketedStart().IsMatch(cleaned);
        if (!isEligible)
        {
            return null;
        }

        var version = rest.Trim(' ', '-', '_', '.');
        if (version.Length > 2 && version[0] == '[' && version[^1] == ']')
        {
            version = version[1..^1].Trim();
        }

        return version.Length == 0 ? null : version;
    }

    private static ExternalIdsDto MergeIds(ExternalIdsDto first, ExternalIdsDto? second)
    {
        if (second is null || second.Values.Count == 0)
        {
            return first;
        }

        if (first.Values.Count == 0)
        {
            return second;
        }

        var merged = new Dictionary<string, string>(second.Values, StringComparer.Ordinal);
        foreach (var (provider, id) in first.Values)
        {
            merged[provider] = id;
        }

        return new ExternalIdsDto(merged);
    }

    [GeneratedRegex(@"^\[([^]]*)\]", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex BracketedStart();
}
