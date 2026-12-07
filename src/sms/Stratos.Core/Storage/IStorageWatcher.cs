// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Storage;

/// <summary>
/// Reports changes below one kind of root as they happen (LIB-04.1), so that the library scan can look at only what
/// changed. A kind without a watcher (SMB) is scanned on a schedule instead (LIB-04.2).
/// </summary>
/// <remarks>
/// Like <see cref="IStorageProvider"/> it exists once per <see cref="StorageKind"/>, serves every root of that kind, and is
/// safe to call from several threads. A watcher only says <i>where</i> something changed; the scan finds out <i>what</i>.
/// </remarks>
public interface IStorageWatcher
{
    /// <summary>Gets the kind of root this watcher watches.</summary>
    StorageKind Kind { get; }

    /// <summary>Starts watching a root and everything below it.</summary>
    /// <param name="root">The root to watch. Its kind is <see cref="Kind"/>.</param>
    /// <param name="onChange">
    /// Called for every change, on a thread of the watcher's choosing; it must return quickly and must not throw.
    /// </param>
    /// <returns>
    /// The watch; disposing it stops the calls. Otherwise <see cref="StorageErrors.Offline(string)"/> when the root cannot
    /// be reached, or <see cref="StorageErrors.WatchUnavailable(string)"/> when the system refuses to watch it (for
    /// example, a limit on watches is reached).
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when the kind of <paramref name="root"/> is not <see cref="Kind"/>.</exception>
    Result<IDisposable> Watch(StorageRoot root, Action<StorageChange> onChange);
}
