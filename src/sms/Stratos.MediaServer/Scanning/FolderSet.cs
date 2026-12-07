// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;

namespace Stratos.MediaServer.Scanning;

/// <summary>
/// The folders of one root that are waiting to be scanned, merged so that none lies inside another: a scan of a folder
/// covers everything below it.
/// </summary>
internal sealed class FolderSet
{
    private readonly List<string> _folders = [];

    /// <summary>Gets the folders, none inside another; the empty path stands for the whole root.</summary>
    public IReadOnlyList<string> Folders => _folders;

    /// <summary>Gets whether no folder is waiting.</summary>
    public bool IsEmpty => _folders.Count == 0;

    /// <summary>Adds a folder, unless a folder that contains it is there already; drops the folders it contains.</summary>
    /// <param name="folder">The folder, a <see cref="StoragePath"/>; empty for the whole root.</param>
    public void Add(string folder)
    {
        if (_folders.Exists(existing => Contains(existing, folder)))
        {
            return;
        }

        _folders.RemoveAll(existing => Contains(folder, existing));
        _folders.Add(folder);
    }

    /// <summary>Adds every folder of another set.</summary>
    /// <param name="other">The set to merge in.</param>
    public void AddRange(FolderSet other)
    {
        foreach (var folder in other._folders)
        {
            Add(folder);
        }
    }

    /// <summary>Removes the first folder and returns it.</summary>
    /// <returns>The folder that was first.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the set is empty.</exception>
    public string TakeFirst()
    {
        if (_folders.Count == 0)
        {
            throw new InvalidOperationException("The folder set is empty.");
        }

        var first = _folders[0];
        _folders.RemoveAt(0);
        return first;
    }

    /// <summary>Gets the folder a changed path lies in.</summary>
    /// <param name="path">The changed file or folder, a <see cref="StoragePath"/>.</param>
    /// <returns>The path without its last segment; empty for an entry directly in the root.</returns>
    public static string FolderOf(string path)
    {
        var separator = path.LastIndexOf(StoragePath.Separator);
        return separator < 0 ? StoragePath.Root : path[..separator];
    }

    private static bool Contains(string ancestor, string folder) =>
        ancestor.Length == 0
        || folder == ancestor
        || (folder.Length > ancestor.Length && folder[ancestor.Length] == StoragePath.Separator && folder.StartsWith(ancestor, StringComparison.Ordinal));
}
