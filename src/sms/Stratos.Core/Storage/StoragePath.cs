// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Storage;

/// <summary>
/// The form of a path below a root, the same for every storage provider: segments separated by
/// <c>/</c>, relative to the root, for example <c>Movies/Alpha (2001)/Alpha.mkv</c>.
/// </summary>
/// <remarks>
/// <para>The empty path is the root itself. A valid path:</para>
/// <list type="bullet">
/// <item><description>has no leading or trailing <c>/</c> and no empty segment;</description></item>
/// <item><description>has no <c>.</c> or <c>..</c> segment, so it cannot leave the root;</description></item>
/// <item><description>
/// contains no backslash and no control character. A backslash separates folders on Windows and on SMB, so
/// a name with one could be read as two segments there. A file whose name contains one is not listed.
/// </description></item>
/// <item><description>is at most <see cref="MaxLength"/> characters long.</description></item>
/// </list>
/// <para>Comparison is ordinal. Whether two spellings name the same file is the storage's business.</para>
/// </remarks>
public static class StoragePath
{
    /// <summary>The character between two segments.</summary>
    public const char Separator = '/';

    /// <summary>The path of the root itself.</summary>
    public const string Root = "";

    /// <summary>The largest number of characters in a path.</summary>
    public const int MaxLength = 4096;

    /// <summary>Tells whether a path has the form this class describes.</summary>
    /// <param name="path">The path to check.</param>
    /// <returns><c>true</c> for the empty path and for every valid path; <c>false</c> otherwise, also for <c>null</c>.</returns>
    public static bool IsValid(string? path)
    {
        if (path is null || path.Length > MaxLength)
        {
            return false;
        }

        if (path.Length == 0)
        {
            return true;
        }

        foreach (var range in path.AsSpan().Split(Separator))
        {
            if (!IsValidName(path.AsSpan(range)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Tells whether a name can be one segment of a path.</summary>
    /// <param name="name">The name of a file or directory.</param>
    /// <returns><c>true</c> when the name is not empty, not <c>.</c> or <c>..</c>, and has no separator, backslash, or control character.</returns>
    public static bool IsValidName(ReadOnlySpan<char> name)
    {
        if (name.IsEmpty || name is "." or "..")
        {
            return false;
        }

        foreach (var character in name)
        {
            if (character is Separator or '\\' || char.IsControl(character))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Appends a name to the path of a directory.</summary>
    /// <param name="directory">The path of the directory. Empty for the root.</param>
    /// <param name="name">The name of the file or directory inside it.</param>
    /// <returns>The path of the child.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <c>null</c>.</exception>
    public static string Combine(string directory, string name)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(name);
        return directory.Length == 0 ? name : string.Concat(directory, "/", name);
    }

    /// <summary>Gets the last segment of a path.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The name of the file or directory. Empty for the root.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="path"/> is <c>null</c>.</exception>
    public static string GetName(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var separator = path.LastIndexOf(Separator);
        return separator < 0 ? path : path[(separator + 1)..];
    }
}
