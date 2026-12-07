// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Storage.Tests.Contracts;

/// <summary>
/// The folders and files the seeded contract suite expects in a root, with content that follows from the
/// path. A fixture writes the tree wherever its provider reads from.
/// </summary>
public static class SeededTree
{
    /// <summary>A film with a plain name: large enough for range reads across several buffers.</summary>
    public const string Film = "movies/Alpha (2001)/Alpha (2001).mkv";

    /// <summary>A file whose folder and name need Unicode, spaces, and an ampersand.</summary>
    public const string UnicodeFile = "movies/Größe & Šuma/Čaj für zwei.mp4";

    /// <summary>A file without content.</summary>
    public const string EmptyFile = "zero.bin";

    /// <summary>A file in a folder whose name starts with a dot.</summary>
    public const string HiddenFile = ".hidden/notes.txt";

    /// <summary>A file of one byte.</summary>
    public const string TinyFile = "music/track 01.flac";

    /// <summary>A folder without entries.</summary>
    public const string EmptyDirectory = "movies/empty";

    /// <summary>Gets the size in bytes of every file, by path.</summary>
    public static IReadOnlyDictionary<string, int> Files { get; } = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        [Film] = 300_000,
        [UnicodeFile] = 70_001,
        [EmptyFile] = 0,
        [HiddenFile] = 12,
        [TinyFile] = 1,
    };

    /// <summary>Gets every folder, parents before children.</summary>
    public static IReadOnlyList<string> Directories { get; } =
    [
        ".hidden",
        "movies",
        "movies/Alpha (2001)",
        "movies/Größe & Šuma",
        EmptyDirectory,
        "music",
    ];

    /// <summary>Creates the content of a seeded file: the same bytes for the same path, every time.</summary>
    /// <param name="path">The path of a file in <see cref="Files"/>.</param>
    /// <returns>The content.</returns>
    public static byte[] GetContent(string path)
    {
        var content = new byte[Files[path]];
        new Random(GetSeed(path)).NextBytes(content);
        return content;
    }

    /// <summary>FNV-1a over the path. <see cref="string.GetHashCode()"/> differs from run to run.</summary>
    private static int GetSeed(string path)
    {
        unchecked
        {
            var hash = (int)2166136261;
            foreach (var character in path)
            {
                hash = (hash ^ character) * 16777619;
            }

            return hash;
        }
    }

    /// <summary>Writes the tree into a folder of the local file system.</summary>
    /// <param name="directory">The folder that becomes the root. It is created when missing.</param>
    public static void WriteTo(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (var folder in Directories)
        {
            Directory.CreateDirectory(Path.Combine(directory, folder));
        }

        foreach (var path in Files.Keys)
        {
            File.WriteAllBytes(Path.Combine(directory, path), GetContent(path));
        }
    }
}
