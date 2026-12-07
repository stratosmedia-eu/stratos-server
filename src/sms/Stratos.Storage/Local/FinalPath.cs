// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Storage.Local;

/// <summary>Finds where a path really leads: every symbolic link on the way followed (what <c>realpath</c> does).</summary>
/// <remarks>
/// The path is walked one name at a time, as the operating system does. A link's target is put in front of the names
/// still to walk, so a link inside it is followed too. On Unix a <c>..</c> goes to the parent of the folder reached so
/// far, which has no links left, and not to the parent as written: in a target <c>evil/../file</c> where <c>evil</c> is a
/// link, the kernel goes up from where <c>evil</c> leads (SEC-06). Windows resolves the <c>..</c> of a link's target as
/// text, so there the target is made absolute that way first.
/// </remarks>
internal static class FinalPath
{
    /// <summary>The most links followed for one path, the same limit as Linux's.</summary>
    private const int MaxLinks = 40;

    private static readonly char[] _separators = OperatingSystem.IsWindows() ? ['\\', '/'] : ['/'];

    /// <summary>Resolves a path.</summary>
    /// <param name="path">An absolute path.</param>
    /// <returns>The final path without links, or <c>null</c> when a part of it does not exist or the links loop.</returns>
    public static string? Resolve(string path)
    {
        var root = Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root) || !Path.IsPathFullyQualified(path))
        {
            return null;
        }

        var links = 0;
        var current = root;
        var pending = new Stack<string>();
        Push(pending, path[root.Length..]);
        while (pending.TryPop(out var name))
        {
            if (name == ".")
            {
                continue;
            }

            if (name == "..")
            {
                // What is reached so far has no links, so its parent can be taken as text.
                current = Path.GetDirectoryName(current) ?? current;
                continue;
            }

            var next = Path.Join(current, name);
            var linkTarget = new FileInfo(next).LinkTarget;
            if (linkTarget is not null)
            {
                if (++links > MaxLinks)
                {
                    return null;
                }

                if (OperatingSystem.IsWindows() && !Path.IsPathRooted(linkTarget))
                {
                    linkTarget = Path.GetFullPath(Path.Join(current, linkTarget));
                }

                if (Path.IsPathRooted(linkTarget))
                {
                    var targetRoot = Path.GetPathRoot(linkTarget);
                    if (string.IsNullOrEmpty(targetRoot) || !Path.IsPathFullyQualified(linkTarget))
                    {
                        return null;
                    }

                    current = targetRoot;
                    linkTarget = linkTarget[targetRoot.Length..];
                }

                Push(pending, linkTarget);
                continue;
            }

            if (!File.Exists(next) && !Directory.Exists(next))
            {
                return null;
            }

            current = next;
        }

        return Path.TrimEndingDirectorySeparator(current);
    }

    // Puts the names of a relative path in front of the names still to walk, the first name on top.
    private static void Push(Stack<string> pending, string relative)
    {
        var names = relative.Split(_separators, StringSplitOptions.RemoveEmptyEntries);
        for (var i = names.Length - 1; i >= 0; i--)
        {
            pending.Push(names[i]);
        }
    }
}
