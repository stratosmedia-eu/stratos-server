// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Storage;

/// <summary>One file or directory below a root, as a storage provider reports it.</summary>
/// <param name="Path">The path relative to the root (<see cref="StoragePath"/>). Empty for the root itself.</param>
/// <param name="IsDirectory"><c>true</c> for a directory, <c>false</c> for a file.</param>
/// <param name="Size">The size of a file in bytes. Zero for a directory.</param>
/// <param name="ModifiedAt">When the file or directory last changed, in UTC.</param>
/// <remarks>
/// A link is reported as what it points to; a link that points nowhere is not reported at all. Path, size,
/// and modification time are what the scanner compares to decide whether a file changed.
/// </remarks>
public sealed record StorageEntry(string Path, bool IsDirectory, long Size, DateTimeOffset ModifiedAt)
{
    /// <summary>Gets the name: the last segment of <see cref="Path"/>. Empty for the root itself.</summary>
    public string Name => StoragePath.GetName(Path);
}
