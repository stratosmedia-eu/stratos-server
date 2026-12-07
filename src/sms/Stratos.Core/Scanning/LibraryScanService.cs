// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Core.Items;
using Stratos.Core.Items.Tags;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Scanning;

/// <summary>
/// Scans a library (LIB-03): walks its roots through their storage providers, asks the media type's scanner and
/// resolver about the entries, compares what it found with the database by path, size, and modification time, and
/// sends new and changed items through the pipeline stages.
/// </summary>
/// <param name="libraries">Loads the library.</param>
/// <param name="items">Creates and deletes items.</param>
/// <param name="store">Keeps the file facts, missing marks, pipeline positions, and root reachability.</param>
/// <param name="folderTags">Keeps the folder tags of items, which the scan writes again on every scan (ORG-02).</param>
/// <param name="rootResolver">Turns a root into a storage root with its logon.</param>
/// <param name="providers">The storage providers, one per kind of root.</param>
/// <param name="scanners">The scanners of the enabled domain plugins, one per media type.</param>
/// <param name="resolvers">The item resolvers of the enabled domain plugins, one per media type.</param>
/// <param name="pipeline">Runs the stages after discovery.</param>
/// <param name="events">Publishes item and progress events.</param>
/// <param name="ids">Creates the identifiers of new items.</param>
/// <param name="time">The clock.</param>
/// <param name="options">The scan settings.</param>
/// <remarks>
/// <para>
/// <b>Unreachable is never empty (D-11).</b> A root that cannot be listed is marked offline and nothing in it changes.
/// A folder below it that cannot be read keeps its items as they are. A root that can be read but lost most of its
/// items at once is held back the same way (the mass-missing guard, LIB-03.6), unless the admin accepts it.
/// </para>
/// <para>
/// <b>Missing, then deleted (LIB-03.3).</b> A known file that is not found is marked missing; the item is deleted, with
/// its watch history, only when it is still missing after <see cref="LibraryScanOptions.MissingGracePeriod"/>.
/// </para>
/// <para>
/// <b>Parts and versions (VID-06.3).</b> A file the resolver calls a part or a version joins the item of its film (same
/// parent, title, and year in the library) as a further file; the first file is the item's own. Each further file is
/// diffed, marked missing, and forgotten like a main file, but alone: the item goes only when every file of it is gone.
/// When the main file goes first, a remaining file takes its place.
/// </para>
/// <para>
/// <b>No change, no write.</b> A rescan that finds everything as it was writes nothing at all.
/// </para>
/// <para>
/// Not safe to run twice at once for one library: the caller keeps one scan per library (LIB-03.4).
/// </para>
/// </remarks>
public sealed class LibraryScanService(
    ILibraryRepository libraries,
    IMediaItemRepository items,
    IScanStore store,
    IItemFolderTagStore folderTags,
    IStorageRootResolver rootResolver,
    IEnumerable<IStorageProvider> providers,
    IEnumerable<IMediaScanner> scanners,
    IEnumerable<IItemResolver> resolvers,
    ScanPipeline pipeline,
    IEventPublisher events,
    IIdGenerator ids,
    TimeProvider time,
    LibraryScanOptions options)
{
    private const int ProgressEvery = 100;

    /// <summary>Scans a library.</summary>
    /// <param name="request">The library and how to scan it.</param>
    /// <param name="cancellationToken">Token to cancel the scan. A canceled scan leaves consistent data: what it did so far stays.</param>
    /// <returns>
    /// What the scan did, or <see cref="LibraryErrors.NotFound"/>, <see cref="ScanErrors.NoScanner"/>,
    /// <see cref="ScanErrors.RootNotFound"/>, or <see cref="ScanErrors.FolderInvalid"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<ScanSummary>> ScanAsync(ScanRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (await libraries.GetByIdAsync(request.LibraryId, cancellationToken).ConfigureAwait(false) is not { } library)
        {
            return LibraryErrors.NotFound(request.LibraryId);
        }

        var scanner = scanners.FirstOrDefault(each => each.MediaType == library.MediaType);
        var resolver = resolvers.FirstOrDefault(each => each.MediaType == library.MediaType);
        if (scanner is null || resolver is null)
        {
            return ScanErrors.NoScanner(library.MediaType);
        }

        var roots = library.Roots;
        if (request.RootId is { } rootId)
        {
            roots = [.. library.Roots.Where(root => root.Id == rootId)];
            if (roots.Count == 0)
            {
                return ScanErrors.RootNotFound(rootId);
            }
        }

        var folder = string.IsNullOrEmpty(request.Folder) ? StoragePath.Root : request.Folder;
        if (folder.Length > 0 && (request.RootId is null || !StoragePath.IsValid(folder)))
        {
            return ScanErrors.FolderInvalid;
        }

        var run = new ScanRun(library, scanner, resolver, request, folder);
        var finished = false;
        try
        {
            await ProgressAsync(run, ScanPhase.Discovering, null, cancellationToken).ConfigureAwait(false);
            foreach (var root in roots)
            {
                await ScanRootAsync(run, root, cancellationToken).ConfigureAwait(false);
            }

            if (run.Removed > 0)
            {
                foreach (var container in await store.DeleteEmptyContainersAsync(library.Id, cancellationToken).ConfigureAwait(false))
                {
                    run.Removed++;
                    await events.PublishAsync(new ItemRemoved(container.ItemId, library.Id, container.Kind, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
                }
            }

            if (run.TagsChanged || run.Removed > 0)
            {
                // A series, season or album holds the tags of what lies below it (ORG-02).
                await folderTags.RebuildContainersAsync(library.Id, cancellationToken).ConfigureAwait(false);
            }

            if (request.Mode == ScanMode.Full)
            {
                await store.ResetStageFailuresAsync(library.Id, cancellationToken).ConfigureAwait(false);
            }

            await pipeline.RunAsync(library, cancellationToken).ConfigureAwait(false);
            await ProgressAsync(run, ScanPhase.Completed, run.Discovered, cancellationToken).ConfigureAwait(false);
            finished = true;
            return run.ToSummary();
        }
        finally
        {
            if (!finished)
            {
                // A scan that threw or was canceled still tells the clients that it stopped.
                await events.PublishAsync(new LibraryScanProgressed(library.Id, ScanPhase.Failed, run.Discovered, null, time.GetUtcNow()), CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Cuts a file time to microseconds, the precision both databases store.</summary>
    /// <param name="value">The time from the storage provider.</param>
    /// <returns>The same time without its last decimal (100-nanosecond ticks below a microsecond).</returns>
    internal static DateTimeOffset ToStoredPrecision(DateTimeOffset value) =>
        new(value.UtcTicks - (value.UtcTicks % 10), TimeSpan.Zero);

    private async Task ScanRootAsync(ScanRun run, LibraryRoot root, CancellationToken cancellationToken)
    {
        var provider = providers.FirstOrDefault(each => each.Kind == root.Kind)
            ?? throw new InvalidOperationException($"No storage provider is registered for roots of kind '{root.Kind}'.");
        var walk = await WalkAsync(run, provider, await rootResolver.ResolveAsync(root, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        var now = time.GetUtcNow();
        if (walk is null)
        {
            run.OfflineRoots.Add(root.Id);
            if (await store.MarkRootOfflineAsync(root.Id, now, cancellationToken).ConfigureAwait(false))
            {
                await events.PublishAsync(new LibraryRootOffline(run.Library.Id, root.Id, root.Location, HeldBack: false, 0, 0, now), cancellationToken).ConfigureAwait(false);
            }

            return;
        }

        var known = (await store.ListFilesAsync(root.Id, cancellationToken).ConfigureAwait(false))
            .Where(file => IsInScope(file.Path, run.Folder))
            .ToArray();
        var active = known.Where(file => file.MissingSince is null).ToArray();
        var vanished = active.Where(file => !walk.Found.ContainsKey(file.Path) && !walk.IsUnreadable(file.Path)).ToArray();
        if (!run.Request.AcceptMassMissing && IsMassMissing(vanished.Length, active.Length))
        {
            run.OfflineRoots.Add(root.Id);
            run.HeldBackRoots.Add(root.Id);
            await store.MarkRootOfflineAsync(root.Id, now, cancellationToken).ConfigureAwait(false);
            await events.PublishAsync(new LibraryRootOffline(run.Library.Id, root.Id, root.Location, HeldBack: true, vanished.Length, active.Length, now), cancellationToken).ConfigureAwait(false);
            return;
        }

        await store.MarkRootOnlineAsync(root.Id, now, cancellationToken).ConfigureAwait(false);
        await ApplyFoundAsync(run, root, walk, known.ToDictionary(file => file.Path, StringComparer.Ordinal), cancellationToken).ConfigureAwait(false);

        if (vanished.Length > 0)
        {
            run.MarkedMissing += await store.MarkMissingAsync([.. vanished.Where(file => file.PartId is null).Select(file => file.ItemId)], now, cancellationToken).ConfigureAwait(false);
            run.MarkedMissing += await store.MarkPartsMissingAsync([.. vanished.Where(file => file.PartId is not null).Select(file => file.PartId!.Value)], now, cancellationToken).ConfigureAwait(false);
        }

        var grace = now - options.MissingGracePeriod;

        // A further file whose grace period is over goes alone. They go first, so that an item whose own file is due too
        // only moves on to a file that is still around.
        var inScopeParts = known.Where(file => file.PartId is not null).Select(file => file.PartId!.Value).ToHashSet();
        foreach (var part in (await store.ListPartsMissingSinceBeforeAsync(root.Id, grace, cancellationToken).ConfigureAwait(false)).Where(part => inScopeParts.Contains(part.PartId)))
        {
            if (await store.DeletePartAsync(part.PartId, cancellationToken).ConfigureAwait(false))
            {
                run.Updated++;
                await PublishUpdatedAsync(run, part.ItemId, cancellationToken).ConfigureAwait(false);
            }
        }

        var inScope = known.Where(file => file.PartId is null).Select(file => file.ItemId).ToHashSet();
        var due = await store.ListMissingSinceBeforeAsync(root.Id, grace, cancellationToken).ConfigureAwait(false);
        foreach (var itemId in due.Where(inScope.Contains))
        {
            // The item lives on while another file of it does: that file becomes its main file.
            if (await store.PromoteFirstPartAsync(itemId, cancellationToken).ConfigureAwait(false))
            {
                run.Updated++;
                await PublishUpdatedAsync(run, itemId, cancellationToken).ConfigureAwait(false);
                continue;
            }

            var item = await items.GetByIdAsync(itemId, cancellationToken).ConfigureAwait(false);
            if (item is not null && await items.DeleteAsync(itemId, cancellationToken).ConfigureAwait(false))
            {
                run.Removed++;
                await events.PublishAsync(new ItemRemoved(itemId, run.Library.Id, item.Kind, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
            }
        }

        if (run.Folder.Length == 0)
        {
            // GAPS #49: the schedule of periodic scans survives a restart.
            await store.MarkRootScannedAsync(root.Id, time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ApplyFoundAsync(ScanRun run, LibraryRoot root, Walk walk, Dictionary<string, ScannedFile> known, CancellationToken cancellationToken)
    {
        var firstStage = pipeline.FirstStage;
        var returned = new List<Guid>();
        var returnedParts = new List<Guid>();
        var tagKeys = await folderTags.ListKeysByRootAsync(root.Id, cancellationToken).ConfigureAwait(false);
        var handled = 0;
        foreach (var (path, entry) in walk.Found.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (++handled % ProgressEvery == 0)
            {
                await ProgressAsync(run, ScanPhase.Resolving, handled, cancellationToken, walk.Found.Count).ConfigureAwait(false);
            }

            var size = entry.IsDirectory ? 0 : entry.Size;
            var modifiedAt = ToStoredPrecision(entry.ModifiedAt);
            if (known.TryGetValue(path, out var file))
            {
                var changed = file.SizeBytes != size || file.ModifiedAt != modifiedAt;
                if (changed || run.Request.Mode == ScanMode.Full)
                {
                    // Recording the file clears its missing mark too.
                    if (file.PartId is { } changedPart)
                    {
                        await store.SavePartAsync(changedPart, size, modifiedAt, cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        await store.SaveFileAsync(file.ItemId, size, modifiedAt, firstStage, cancellationToken).ConfigureAwait(false);
                    }

                    run.Updated++;
                    run.Returned += file.MissingSince is null ? 0 : 1;
                    await PublishUpdatedAsync(run, file.ItemId, cancellationToken).ConfigureAwait(false);
                }
                else if (file.MissingSince is not null)
                {
                    (file.PartId is null ? returned : returnedParts).Add(file.PartId ?? file.ItemId);
                }

                if (file.PartId is null)
                {
                    // The layout is read again on every scan, so a file moved between grouping folders changes its tags (ORG-02).
                    var current = await run.Resolver.ResolveAsync(new ScanEntry(path, entry.IsDirectory, entry.IsDirectory ? null : size, run.Library.Content), cancellationToken).ConfigureAwait(false);
                    await SyncFolderTagsAsync(run, file.ItemId, current, tagKeys.GetValueOrDefault(file.ItemId), cancellationToken).ConfigureAwait(false);
                }

                continue;
            }

            var resolution = await run.Resolver.ResolveAsync(new ScanEntry(path, entry.IsDirectory, entry.IsDirectory ? null : size, run.Library.Content), cancellationToken).ConfigureAwait(false);
            if (resolution is { PartNumber: not null } or { VersionName: not null }
                && await JoinItemAsync(run, root, path, resolution, size, modifiedAt, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            var created = resolution is null ? null : await CreateItemAsync(run, root, path, resolution, cancellationToken).ConfigureAwait(false);
            if (created is not { } item)
            {
                run.Unresolved++;
                continue;
            }

            await store.SaveFileAsync(item.Id, size, modifiedAt, firstStage, cancellationToken).ConfigureAwait(false);
            await SyncFolderTagsAsync(run, item.Id, resolution, null, cancellationToken).ConfigureAwait(false);
            run.Added++;
            await events.PublishAsync(new ItemAdded(item.Id, run.Library.Id, item.Kind, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        }

        if (returned.Count > 0)
        {
            run.Returned += await store.ClearMissingAsync(returned, cancellationToken).ConfigureAwait(false);
        }

        if (returnedParts.Count > 0)
        {
            run.Returned += await store.ClearPartsMissingAsync(returnedParts, cancellationToken).ConfigureAwait(false);
        }
    }

    // Stores the folder tags of an item when they differ from the stored ones (compared by key, so a rescan writes nothing).
    private async Task SyncFolderTagsAsync(ScanRun run, Guid itemId, ItemResolution? resolution, IReadOnlyList<string>? storedKeys, CancellationToken cancellationToken)
    {
        if (resolution is null)
        {
            return;
        }

        var wanted = FolderTag.From(resolution.FolderTags);
        var same = wanted.Count == (storedKeys?.Count ?? 0) && wanted.All(tag => storedKeys!.Contains(tag.Key));
        if (!same)
        {
            await folderTags.ReplaceAsync(itemId, wanted, cancellationToken).ConfigureAwait(false);
            run.TagsChanged = true;
        }
    }

    /// <summary>
    /// Adds a file that is a part or a version of a film as a further file of the film's item (VID-06.3), when the library
    /// has that item already: same parent, title, and year, and a file of its own.
    /// </summary>
    /// <returns><c>false</c> when there is no such item: the file then becomes an item, and its main file.</returns>
    private async Task<bool> JoinItemAsync(ScanRun run, LibraryRoot root, string path, ItemResolution resolution, long size, DateTimeOffset modifiedAt, CancellationToken cancellationToken)
    {
        var identity = resolution.Item;
        var parentId = await EnsureContainerAsync(run, identity.Parent, cancellationToken).ConfigureAwait(false);
        if (identity.Parent is not null && parentId is null)
        {
            return false;
        }

        if (await store.FindFileItemAsync(run.Library.Id, parentId, identity.Kind, identity.Title, identity.Year, cancellationToken).ConfigureAwait(false) is not { } itemId)
        {
            return false;
        }

        var part = new ItemPart(
            ids.NewId(),
            itemId,
            root.Id,
            path,
            resolution.PartNumber is >= 1 ? resolution.PartNumber : null,
            string.IsNullOrEmpty(resolution.VersionName) ? null : resolution.VersionName,
            size,
            modifiedAt);
        await store.AddPartAsync(part, cancellationToken).ConfigureAwait(false);
        run.Updated++;
        await PublishUpdatedAsync(run, itemId, cancellationToken).ConfigureAwait(false);
        return true;
    }

    private async Task<MediaItem?> CreateItemAsync(ScanRun run, LibraryRoot root, string path, ItemResolution resolution, CancellationToken cancellationToken)
    {
        var identity = resolution.Item;
        var parentId = await EnsureContainerAsync(run, identity.Parent, cancellationToken).ConfigureAwait(false);
        if (identity.Parent is not null && parentId is null)
        {
            return null;
        }

        var externalIds = ExternalIds.Create(identity.ExternalIds.Values);
        var item = MediaItem.Create(
            ids.NewId(),
            run.Library.Id,
            identity.Kind,
            identity.Title,
            time.GetUtcNow(),
            parentId,
            year: identity.Year,
            rootId: root.Id,
            path: path,
            externalIds: externalIds.IsSuccess ? externalIds.Value : null,
            indexNumber: identity.IndexNumber,
            indexNumberEnd: identity.IndexNumberEnd);
        if (item.IsFailure)
        {
            return null;
        }

        var added = await items.AddAsync(item.Value, cancellationToken).ConfigureAwait(false);
        return added.IsSuccess ? item.Value : null;
    }

    /// <summary>Finds or creates the chain of items an item hangs under (series → season), top first.</summary>
    private async Task<Guid?> EnsureContainerAsync(ScanRun run, ItemIdentity? identity, CancellationToken cancellationToken)
    {
        if (identity is null)
        {
            return null;
        }

        var parentId = await EnsureContainerAsync(run, identity.Parent, cancellationToken).ConfigureAwait(false);
        if (identity.Parent is not null && parentId is null)
        {
            return null;
        }

        var key = (parentId, identity.Kind, identity.Title, identity.Year);
        if (run.Containers.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var existing = await store.FindContainerAsync(run.Library.Id, parentId, identity.Kind, identity.Title, identity.Year, cancellationToken).ConfigureAwait(false);
        if (existing is { } found)
        {
            run.Containers[key] = found;
            return found;
        }

        var externalIds = ExternalIds.Create(identity.ExternalIds.Values);
        var container = MediaItem.Create(
            ids.NewId(),
            run.Library.Id,
            identity.Kind,
            identity.Title,
            time.GetUtcNow(),
            parentId,
            year: identity.Year,
            externalIds: externalIds.IsSuccess ? externalIds.Value : null,
            indexNumber: identity.IndexNumber,
            indexNumberEnd: identity.IndexNumberEnd);
        if (container.IsFailure || (await items.AddAsync(container.Value, cancellationToken).ConfigureAwait(false)).IsFailure)
        {
            return null;
        }

        run.Containers[key] = container.Value.Id;
        await events.PublishAsync(new ItemAdded(container.Value.Id, run.Library.Id, container.Value.Kind, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        return container.Value.Id;
    }

    /// <summary>Walks one root (or the request's folder of it). <c>null</c> when the root is offline.</summary>
    private async Task<Walk?> WalkAsync(ScanRun run, IStorageProvider provider, StorageRoot root, CancellationToken cancellationToken)
    {
        var walk = new Walk();
        var folders = new Queue<string>([run.Folder]);
        while (folders.TryDequeue(out var folder))
        {
            var listing = await provider.ListAsync(root, folder, cancellationToken).ConfigureAwait(false);
            if (listing.IsFailure)
            {
                if (StorageErrors.IsOffline(listing.Error))
                {
                    return null;
                }

                // The folder to scan is gone: everything that was in it is missing, which the guard still judges.
                if (folder == run.Folder && folder.Length > 0 && listing.Error == StorageErrors.NotFound)
                {
                    continue;
                }

                walk.Unreadable.Add(folder);
                continue;
            }

            foreach (var entry in listing.Value)
            {
                if (entry.Path.Length > StoragePath.MaxLength)
                {
                    // Longer than any path the library stores (GAPS #24): counted and named in the summary, never inspected.
                    run.SkippedPaths.Add(ShortenForLog(entry.Path));
                }
                else
                {
                    var decision = await run.Scanner.InspectAsync(new ScanEntry(entry.Path, entry.IsDirectory, entry.IsDirectory ? null : entry.Size, run.Library.Content), cancellationToken).ConfigureAwait(false);
                    if (decision == ScanDecision.Descend && entry.IsDirectory)
                    {
                        folders.Enqueue(entry.Path);
                    }
                    else if (decision == ScanDecision.Resolve)
                    {
                        walk.Found[entry.Path] = entry;
                    }
                }

                if (++run.Discovered % ProgressEvery == 0)
                {
                    await ProgressAsync(run, ScanPhase.Discovering, run.Discovered, cancellationToken).ConfigureAwait(false);
                }
            }
        }

        return walk;
    }

    /// <summary>
    /// Shortens a path for a log line: its first and last 40 characters around an ellipsis, with its length, so the full
    /// path (which may hold personal folder names) is not written out.
    /// </summary>
    /// <param name="path">The storage path.</param>
    /// <returns>The path itself when it is short, otherwise the shortened form.</returns>
    internal static string ShortenForLog(string path)
    {
        const int Keep = 40;
        return path.Length <= Keep * 2
            ? path
            : $"{path[..Keep]}…{path[^Keep..]} ({path.Length} characters)";
    }

    private bool IsMassMissing(int vanished, int active) =>
        vanished > 0 && (vanished == active || (vanished > options.MassMissingShare * active && vanished >= options.MassMissingMinimum));

    private static bool IsInScope(string path, string folder) =>
        folder.Length == 0 || path == folder || path.StartsWith(folder + StoragePath.Separator, StringComparison.Ordinal);

    private async Task PublishUpdatedAsync(ScanRun run, Guid itemId, CancellationToken cancellationToken)
    {
        if (await items.GetByIdAsync(itemId, cancellationToken).ConfigureAwait(false) is { } item)
        {
            await events.PublishAsync(new ItemUpdated(itemId, run.Library.Id, item.Kind, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        }
    }

    private Task ProgressAsync(ScanRun run, ScanPhase phase, int? scanned, CancellationToken cancellationToken, int? total = null) =>
        events.PublishAsync(new LibraryScanProgressed(run.Library.Id, phase, scanned ?? 0, total, time.GetUtcNow()), cancellationToken);

    /// <summary>What a walk of one root found.</summary>
    private sealed class Walk
    {
        /// <summary>Gets the entries the scanner handed to the resolver, by path.</summary>
        public Dictionary<string, StorageEntry> Found { get; } = new(StringComparer.Ordinal);

        /// <summary>Gets the folders that could not be read: what was known below them is left as it is.</summary>
        public List<string> Unreadable { get; } = [];

        public bool IsUnreadable(string path) => Unreadable.Any(folder => IsInScope(path, folder));
    }

    /// <summary>The state of one scan.</summary>
    private sealed class ScanRun(Library library, IMediaScanner scanner, IItemResolver resolver, ScanRequest request, string folder)
    {
        public Library Library { get; } = library;

        public IMediaScanner Scanner { get; } = scanner;

        public IItemResolver Resolver { get; } = resolver;

        public ScanRequest Request { get; } = request;

        public string Folder { get; } = folder;

        public Dictionary<(Guid? ParentId, Sdk.ItemKind Kind, string Title, int? Year), Guid> Containers { get; } = [];

        public List<Guid> OfflineRoots { get; } = [];

        public List<Guid> HeldBackRoots { get; } = [];

        public int Discovered { get; set; }

        public int Added { get; set; }

        public int Updated { get; set; }

        public int MarkedMissing { get; set; }

        public int Returned { get; set; }

        public int Removed { get; set; }

        public int Unresolved { get; set; }

        public List<string> SkippedPaths { get; } = [];

        public bool TagsChanged { get; set; }

        public ScanSummary ToSummary() => new(
            Added, Updated, MarkedMissing, Returned, Removed, Unresolved, OfflineRoots, HeldBackRoots, SkippedPaths.Count, SkippedPaths);
    }
}
