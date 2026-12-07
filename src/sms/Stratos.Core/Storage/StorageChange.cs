// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Storage;

/// <summary>One change an <see cref="IStorageWatcher"/> reports.</summary>
/// <param name="Path">
/// The file or folder that was created, changed, deleted, or renamed (both names for a rename), relative to the root in
/// the form <see cref="StoragePath"/> describes; <c>null</c> when the watcher lost track (an overflowing buffer, an
/// error), and anything below the root may have changed.
/// </param>
public readonly record struct StorageChange(string? Path)
{
    /// <summary>Gets the change that says the watcher lost track of the root.</summary>
    public static StorageChange LostTrack => default;

    /// <summary>Gets whether the watcher lost track, so the whole root must be looked at again.</summary>
    public bool IsLostTrack => Path is null;
}
