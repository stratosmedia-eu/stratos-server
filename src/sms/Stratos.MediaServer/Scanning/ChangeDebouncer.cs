// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Scanning;
using Stratos.Core.Storage;

namespace Stratos.MediaServer.Scanning;

/// <summary>
/// Collects the changes of watched roots until each root is quiet, and hands out the scans they need one library at a
/// time (LIB-04.1). Safe to call from several threads: the watchers report from their own.
/// </summary>
/// <param name="quietTime">How long a root must be without changes before its folders are scanned.</param>
/// <param name="time">The clock.</param>
/// <param name="maxWait">
/// The longest a root waits after its first change, however long the changes keep coming (a download into a library folder
/// never goes quiet). Zero or less means no limit.
/// </param>
/// <remarks>
/// A root goes through two stages. While changes keep coming, its folders wait (<i>pending</i>); once it has been quiet
/// for <paramref name="quietTime"/>, or <paramref name="maxWait"/> has passed since its first change, they are <i>ready</i>. Ready folders are started one per library and call of
/// <see cref="Dispatch"/>; when the start is refused because the library is being scanned, they stay ready and are tried
/// at the next call. Folders are merged in both stages (<see cref="FolderSet"/>), so a library that is busy for a long
/// time does not collect a long queue.
/// </remarks>
internal sealed class ChangeDebouncer(TimeSpan quietTime, TimeProvider time, TimeSpan maxWait = default)
{
    private readonly Lock _lock = new();
    private readonly Dictionary<RootKey, Pending> _pending = [];
    private readonly Dictionary<RootKey, FolderSet> _ready = [];

    /// <summary>Records that a file or folder below a root changed.</summary>
    /// <param name="libraryId">The library of the root.</param>
    /// <param name="rootId">The root.</param>
    /// <param name="path">The changed file or folder, relative to the root; its folder is what is scanned.</param>
    public void Changed(Guid libraryId, Guid rootId, string path) => AddPending(new(libraryId, rootId), FolderSet.FolderOf(path));

    /// <summary>Records that a root's watcher lost track: the whole root is scanned once it is quiet.</summary>
    /// <param name="libraryId">The library of the root.</param>
    /// <param name="rootId">The root.</param>
    public void LostTrack(Guid libraryId, Guid rootId) => AddPending(new(libraryId, rootId), StoragePath.Root);

    /// <summary>Makes a scan of a whole root ready at once, without the quiet time (a scheduled scan).</summary>
    /// <param name="libraryId">The library of the root.</param>
    /// <param name="rootId">The root.</param>
    public void Due(Guid libraryId, Guid rootId)
    {
        lock (_lock)
        {
            Ready(new(libraryId, rootId)).Add(StoragePath.Root);
        }
    }

    /// <summary>Moves the quiet roots to ready and tries to start one ready scan per library.</summary>
    /// <param name="start">Starts a scan; returns <c>false</c> when the library is busy, and the folder then stays ready.</param>
    /// <returns>The scans that were started.</returns>
    public IReadOnlyList<ScanRequest> Dispatch(Func<ScanRequest, bool> start)
    {
        ArgumentNullException.ThrowIfNull(start);
        var started = new List<ScanRequest>();
        lock (_lock)
        {
            var now = time.GetUtcNow();
            foreach (var (key, pending) in _pending.Where(entry => now - entry.Value.LastChange >= quietTime || (maxWait > TimeSpan.Zero && now - entry.Value.FirstChange >= maxWait)).ToArray())
            {
                Ready(key).AddRange(pending.Folders);
                _pending.Remove(key);
            }

            var tried = new HashSet<Guid>();
            foreach (var (key, folders) in _ready.ToArray())
            {
                // One start per library and call: the next one would be refused while the first runs.
                if (!tried.Add(key.LibraryId))
                {
                    continue;
                }

                var folder = folders.Folders[0];
                var request = new ScanRequest(key.LibraryId, ScanMode.Incremental, AcceptMassMissing: false, key.RootId, folder.Length == 0 ? null : folder);
                if (!start(request))
                {
                    continue;
                }

                started.Add(request);
                folders.TakeFirst();
                if (folders.IsEmpty)
                {
                    _ready.Remove(key);
                }
            }
        }

        return started;
    }

    /// <summary>Forgets everything waiting for a root that is no longer watched or no longer exists.</summary>
    /// <param name="libraryId">The library of the root.</param>
    /// <param name="rootId">The root.</param>
    public void Forget(Guid libraryId, Guid rootId)
    {
        lock (_lock)
        {
            _pending.Remove(new(libraryId, rootId));
            _ready.Remove(new(libraryId, rootId));
        }
    }

    private void AddPending(RootKey key, string folder)
    {
        lock (_lock)
        {
            if (!_pending.TryGetValue(key, out var pending))
            {
                pending = new Pending();
                _pending[key] = pending;
            }

            var now = time.GetUtcNow();
            if (pending.Folders.IsEmpty)
            {
                pending.FirstChange = now;
            }

            pending.Folders.Add(folder);
            pending.LastChange = now;
        }
    }

    private FolderSet Ready(RootKey key)
    {
        if (!_ready.TryGetValue(key, out var folders))
        {
            folders = new FolderSet();
            _ready[key] = folders;
        }

        return folders;
    }

    private readonly record struct RootKey(Guid LibraryId, Guid RootId);

    private sealed class Pending
    {
        public FolderSet Folders { get; } = new();

        public DateTimeOffset FirstChange { get; set; }

        public DateTimeOffset LastChange { get; set; }
    }
}
