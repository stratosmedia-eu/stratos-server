// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Core.Items;
using Stratos.Core.Items.Tags;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Core.Storage;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Tests.Scanning;

/// <summary>
/// Everything a <see cref="LibraryScanService"/> talks to, in memory: a file tree per root, the items, the scan store,
/// and the events. Every write that changes something is counted, so a test can prove that a quiet rescan writes nothing.
/// </summary>
internal sealed class ScanWorld
{
    public ScanWorld(params string[] rootLocations)
    {
        Roots = [.. rootLocations.Select(location => LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Local, location).Value)];
        Library = Library.Create(Guid.CreateVersion7(), "Filmovi", MediaType.Video, Roots, "video", Clock.Now, content: LibraryContent.Films).Value;
        foreach (var root in Roots)
        {
            Files[root.Location] = new Dictionary<string, (long Size, DateTimeOffset ModifiedAt)>(StringComparer.Ordinal);
        }
    }

    public MutableClock Clock { get; } = new(new DateTimeOffset(2026, 10, 16, 12, 0, 0, TimeSpan.Zero));

    public IReadOnlyList<LibraryRoot> Roots { get; }

    public Library Library { get; }

    /// <summary>Gets the files of each root location, by path below it.</summary>
    public Dictionary<string, Dictionary<string, (long Size, DateTimeOffset ModifiedAt)>> Files { get; } = [];

    /// <summary>Gets the root locations that cannot be read at all.</summary>
    public HashSet<string> OfflineLocations { get; } = [];

    /// <summary>Gets the folders (as "location|path") that cannot be listed.</summary>
    public HashSet<string> UnreadableFolders { get; } = [];

    public Dictionary<Guid, MediaItem> Items { get; } = [];

    public Dictionary<Guid, FileState> FileStates { get; } = [];

    /// <summary>Gets the further files of items (parts and versions), by row.</summary>
    public Dictionary<Guid, PartState> Parts { get; } = [];

    public Dictionary<Guid, DateTimeOffset?> RootOfflineSince { get; } = [];

    public Dictionary<Guid, DateTimeOffset> RootScannedAt { get; } = [];

    public List<IDomainEvent> Events { get; } = [];

    public int Writes { get; set; }

    public Dictionary<Guid, string[]> FolderTagKeys { get; } = [];

    public int FolderTagWrites { get; set; }

    public List<IScanStage> Stages { get; } = [];

    public LibraryScanOptions Options { get; set; } = new();

    public void AddFile(string path, long size = 1000, int rootIndex = 0) =>
        Files[Roots[rootIndex].Location][path] = (size, Clock.Now.AddDays(-1).AddTicks(7));

    public LibraryScanService CreateService()
    {
        var store = new Store(this);
        var items = new ItemRepository(this);
        var pipeline = new ScanPipeline(Stages, items, store, new Publisher(this), Clock, Options);
        return new LibraryScanService(
            new LibraryRepository(this),
            items,
            store,
            new TagStore(this),
            new StorageRootResolver(Substitute.For<IStorageCredentialStore>()),
            [new Storage(this)],
            [new TestScanner()],
            [new TestResolver()],
            pipeline,
            new Publisher(this),
            new Ids(),
            Clock,
            Options);
    }

    public MediaItem ItemAt(string path) => Items.Values.Single(item => item.Path == path);

    internal sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    internal sealed class PartState(ItemPart part)
    {
        public ItemPart Part { get; set; } = part;

        public DateTimeOffset? MissingSince { get; set; }
    }

    internal sealed class FileState
    {
        public long Size { get; set; }

        public DateTimeOffset ModifiedAt { get; set; }

        public DateTimeOffset? MissingSince { get; set; }

        public ScanPhase? NextStage { get; set; }

        public int Attempts { get; set; }

        public string? Error { get; set; }

        public DateTimeOffset? RetryAt { get; set; }

        public int LookupAttempts { get; set; }

        public DateTimeOffset? LookupRetryAt { get; set; }
    }

    /// <summary>Descends into folders and picks <c>.mkv</c> files; skips everything else.</summary>
    private sealed class TestScanner : IMediaScanner
    {
        public MediaType MediaType => MediaType.Video;

        public ValueTask<ScanDecision> InspectAsync(ScanEntry entry, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(entry.IsDirectory ? ScanDecision.Descend
                : entry.Name.EndsWith(".mkv", StringComparison.Ordinal) ? ScanDecision.Resolve
                : ScanDecision.Skip);
    }

    /// <summary><c>Show/Season N/file.mkv</c> is an episode below a season and a series; any other <c>.mkv</c> a movie; <c>bad*</c> nothing.</summary>
    private sealed class TestResolver : IItemResolver
    {
        public MediaType MediaType => MediaType.Video;

        public ValueTask<ItemResolution?> ResolveAsync(ScanEntry entry, CancellationToken cancellationToken = default)
        {
            var title = Path.GetFileNameWithoutExtension(entry.Name);
            if (title.StartsWith("bad", StringComparison.Ordinal))
            {
                return ValueTask.FromResult<ItemResolution?>(null);
            }

            var parts = entry.Path.Split('/');
            if (parts.Length == 3 && parts[1].StartsWith("Season ", StringComparison.Ordinal))
            {
                var series = new ItemIdentity(ItemKind.Series, parts[0]);
                var seasonNumber = int.Parse(parts[1]["Season ".Length..], System.Globalization.CultureInfo.InvariantCulture);
                var season = new ItemIdentity(ItemKind.Season, parts[1]) { Parent = series, IndexNumber = seasonNumber };
                var episodeNumber = title.Length >= 6 && title[0] == 'S' && title[3] == 'E'
                    ? int.Parse(title.AsSpan(4, 2), System.Globalization.CultureInfo.InvariantCulture)
                    : (int?)null;
                return ValueTask.FromResult<ItemResolution?>(new ItemResolution(new ItemIdentity(ItemKind.Episode, title) { Parent = season, IndexNumber = episodeNumber }));
            }

            // "Film cd2" is part 2 of "Film"; "Film - 4K" is a version of "Film".
            var split = title.LastIndexOf(" cd", StringComparison.Ordinal);
            if (split > 0 && int.TryParse(title.AsSpan(split + 3), System.Globalization.CultureInfo.InvariantCulture, out var partNumber))
            {
                return ValueTask.FromResult<ItemResolution?>(new ItemResolution(new ItemIdentity(ItemKind.Movie, title[..split])) { PartNumber = partNumber });
            }

            var dash = title.IndexOf(" - ", StringComparison.Ordinal);
            if (dash > 0)
            {
                return ValueTask.FromResult<ItemResolution?>(new ItemResolution(new ItemIdentity(ItemKind.Movie, title[..dash])) { VersionName = title[(dash + 3)..] });
            }

            // Folders named "G_..." only group: they are the movie's folder tags.
            return ValueTask.FromResult<ItemResolution?>(new ItemResolution(new ItemIdentity(ItemKind.Movie, title)) { FolderTags = [.. parts.SkipLast(1).Where(part => part.StartsWith("G_", StringComparison.Ordinal))] });
        }
    }

    private sealed class TagStore(ScanWorld world) : IItemFolderTagStore
    {
        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> ListKeysByRootAsync(Guid rootId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlyList<string>>>(world.FolderTagKeys.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<string>)pair.Value));

        public Task ReplaceAsync(Guid itemId, IReadOnlyList<FolderTag> tags, CancellationToken cancellationToken = default)
        {
            world.FolderTagWrites++;
            if (tags.Count == 0)
            {
                world.FolderTagKeys.Remove(itemId);
            }
            else
            {
                world.FolderTagKeys[itemId] = [.. tags.Select(tag => tag.Key)];
            }

            return Task.CompletedTask;
        }

        public Task RebuildContainersAsync(Guid libraryId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class Ids : IIdGenerator
    {
        public Guid NewId() => Guid.CreateVersion7();
    }

    private sealed class Publisher(ScanWorld world) : IEventPublisher
    {
        public Task PublishAsync<TEvent>(TEvent domainEvent, CancellationToken cancellationToken = default)
            where TEvent : IDomainEvent
        {
            world.Events.Add(domainEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class Storage(ScanWorld world) : IStorageProvider
    {
        public StorageKind Kind => StorageKind.Local;

        public Task<Result<IReadOnlyList<StorageEntry>>> ListAsync(StorageRoot root, string path, CancellationToken cancellationToken = default)
        {
            if (world.OfflineLocations.Contains(root.Location))
            {
                return Task.FromResult(Result.Failure<IReadOnlyList<StorageEntry>>(StorageErrors.Offline("Test.")));
            }

            if (world.UnreadableFolders.Contains($"{root.Location}|{path}"))
            {
                return Task.FromResult(Result.Failure<IReadOnlyList<StorageEntry>>(StorageErrors.AccessDenied));
            }

            var files = world.Files[root.Location];
            var prefix = path.Length == 0 ? string.Empty : path + "/";
            var children = new Dictionary<string, StorageEntry>(StringComparer.Ordinal);
            foreach (var (filePath, (size, modifiedAt)) in files.Where(pair => pair.Key.StartsWith(prefix, StringComparison.Ordinal)))
            {
                var rest = filePath[prefix.Length..];
                var slash = rest.IndexOf('/', StringComparison.Ordinal);
                var childPath = prefix + (slash < 0 ? rest : rest[..slash]);
                children[childPath] = slash < 0
                    ? new StorageEntry(childPath, IsDirectory: false, size, modifiedAt)
                    : new StorageEntry(childPath, IsDirectory: true, 0, DateTimeOffset.UnixEpoch);
            }

            if (path.Length > 0 && children.Count == 0)
            {
                return Task.FromResult(Result.Failure<IReadOnlyList<StorageEntry>>(StorageErrors.NotFound));
            }

            return Task.FromResult(Result.Success<IReadOnlyList<StorageEntry>>([.. children.Values.OrderBy(entry => entry.Path, StringComparer.Ordinal)]));
        }

        public Task<Result<StorageEntry>> StatAsync(StorageRoot root, string path, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<Stream>> OpenReadAsync(StorageRoot root, string path, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class LibraryRepository(ScanWorld world) : ILibraryRepository
    {
        public Task<Library?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(id == world.Library.Id ? world.Library : null);

        public Task<LibraryRoot?> GetRootAsync(Guid rootId, CancellationToken cancellationToken = default) =>
            Task.FromResult(world.Library.Roots.FirstOrDefault(root => root.Id == rootId));

        public Task<IReadOnlyList<Library>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Library>>([world.Library]);

        public Task<Result> AddAsync(Library library, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result> UpdateAsync(Library library, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<long> CountItemsInRootsAsync(Guid libraryId, IReadOnlyCollection<Guid> rootIds, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class ItemRepository(ScanWorld world) : IMediaItemRepository
    {
        public Task<MediaItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(world.Items.GetValueOrDefault(id));

        public Task<MediaItem?> GetByPathAsync(Guid rootId, string path, CancellationToken cancellationToken = default) =>
            Task.FromResult(world.Items.Values.FirstOrDefault(item => item.RootId == rootId && item.Path == path));

        public Task<IReadOnlyList<MediaItem>> GetChildrenAsync(Guid parentId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MediaItem>>([.. world.Items.Values.Where(item => item.ParentId == parentId)]);

        public Task<Result> AddAsync(MediaItem item, CancellationToken cancellationToken = default)
        {
            world.Writes++;
            world.Items[item.Id] = item;
            return Task.FromResult(Result.Success());
        }

        public Task<Result> UpdateAsync(MediaItem item, CancellationToken cancellationToken = default)
        {
            world.Writes++;
            world.Items[item.Id] = item;
            return Task.FromResult(Result.Success());
        }

        public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
        {
            world.Writes++;
            world.FileStates.Remove(id);
            foreach (var part in world.Parts.Values.Where(part => part.Part.ItemId == id).ToArray())
            {
                world.Parts.Remove(part.Part.Id);
            }

            return Task.FromResult(world.Items.Remove(id));
        }

        public Task<IReadOnlyList<MediaStream>> GetStreamsAsync(Guid itemId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MediaStream>>([]);

        public Task<Result> ReplaceStreamsAsync(Guid itemId, IReadOnlyList<MediaStream> streams, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class Store(ScanWorld world) : IScanStore
    {
        public Task<IReadOnlyList<ScannedFile>> ListFilesAsync(Guid rootId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ScannedFile>>([.. world.Items.Values
                .Where(item => item.RootId == rootId)
                .Select(item => world.FileStates.TryGetValue(item.Id, out var state)
                    ? new ScannedFile(item.Id, item.Path!, state.Size, state.ModifiedAt, state.MissingSince)
                    : new ScannedFile(item.Id, item.Path!, null, null, null)),
                .. world.Parts.Values
                    .Where(state => state.Part.RootId == rootId)
                    .Select(state => new ScannedFile(state.Part.ItemId, state.Part.Path, state.Part.SizeBytes, state.Part.ModifiedAt, state.MissingSince, state.Part.Id))]);

        public Task SaveFileAsync(Guid itemId, long sizeBytes, DateTimeOffset modifiedAt, ScanPhase? nextStage, CancellationToken cancellationToken = default)
        {
            world.Writes++;
            world.FileStates[itemId] = new FileState { Size = sizeBytes, ModifiedAt = modifiedAt, NextStage = nextStage };
            return Task.CompletedTask;
        }

        public Task<int> MarkMissingAsync(IReadOnlyCollection<Guid> itemIds, DateTimeOffset since, CancellationToken cancellationToken = default)
        {
            var changed = 0;
            foreach (var id in itemIds)
            {
                var state = world.FileStates.TryGetValue(id, out var existing) ? existing : world.FileStates[id] = new FileState();
                if (state.MissingSince is null)
                {
                    state.MissingSince = since;
                    changed++;
                }
            }

            world.Writes += changed;
            return Task.FromResult(changed);
        }

        public Task<int> ClearMissingAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default)
        {
            var changed = 0;
            foreach (var id in itemIds)
            {
                if (world.FileStates.TryGetValue(id, out var state) && state.MissingSince is not null)
                {
                    state.MissingSince = null;
                    changed++;
                }
            }

            world.Writes += changed;
            return Task.FromResult(changed);
        }

        public Task<IReadOnlyList<Guid>> ListMissingSinceBeforeAsync(Guid rootId, DateTimeOffset before, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>([.. world.Items.Values
                .Where(item => item.RootId == rootId && world.FileStates.TryGetValue(item.Id, out var state) && state.MissingSince < before)
                .Select(item => item.Id)]);

        public Task<Guid?> FindContainerAsync(Guid libraryId, Guid? parentId, ItemKind kind, string title, int? year, CancellationToken cancellationToken = default) =>
            Task.FromResult(world.Items.Values
                .Where(item => item.RootId is null && item.ParentId == parentId && item.Kind == kind && item.Title == title && item.Year == year)
                .Select(item => (Guid?)item.Id)
                .FirstOrDefault());

        public Task<Guid?> FindFileItemAsync(Guid libraryId, Guid? parentId, ItemKind kind, string title, int? year, CancellationToken cancellationToken = default) =>
            Task.FromResult(world.Items.Values
                .Where(item => item.RootId is not null && item.ParentId == parentId && item.Kind == kind && item.Title == title && item.Year == year)
                .Select(item => (Guid?)item.Id)
                .FirstOrDefault());

        public Task AddPartAsync(ItemPart part, CancellationToken cancellationToken = default)
        {
            world.Writes++;
            world.Parts[part.Id] = new PartState(part);
            return Task.CompletedTask;
        }

        public Task SavePartAsync(Guid partId, long sizeBytes, DateTimeOffset modifiedAt, CancellationToken cancellationToken = default)
        {
            world.Writes++;
            var state = world.Parts[partId];
            state.Part = state.Part with { SizeBytes = sizeBytes, ModifiedAt = modifiedAt };
            state.MissingSince = null;
            return Task.CompletedTask;
        }

        public Task<int> MarkPartsMissingAsync(IReadOnlyCollection<Guid> partIds, DateTimeOffset since, CancellationToken cancellationToken = default)
        {
            var marked = partIds.Select(id => world.Parts[id]).Where(state => state.MissingSince is null).ToArray();
            foreach (var state in marked)
            {
                state.MissingSince = since;
            }

            world.Writes += marked.Length;
            return Task.FromResult(marked.Length);
        }

        public Task<int> ClearPartsMissingAsync(IReadOnlyCollection<Guid> partIds, CancellationToken cancellationToken = default)
        {
            var marked = partIds.Select(id => world.Parts[id]).Where(state => state.MissingSince is not null).ToArray();
            foreach (var state in marked)
            {
                state.MissingSince = null;
            }

            world.Writes += marked.Length;
            return Task.FromResult(marked.Length);
        }

        public Task<IReadOnlyList<MissingPart>> ListPartsMissingSinceBeforeAsync(Guid rootId, DateTimeOffset before, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MissingPart>>([.. world.Parts.Values
                .Where(state => state.Part.RootId == rootId && state.MissingSince < before)
                .Select(state => new MissingPart(state.Part.Id, state.Part.ItemId))]);

        public Task<bool> DeletePartAsync(Guid partId, CancellationToken cancellationToken = default)
        {
            var removed = world.Parts.Remove(partId);
            world.Writes += removed ? 1 : 0;
            return Task.FromResult(removed);
        }

        public Task<bool> PromoteFirstPartAsync(Guid itemId, CancellationToken cancellationToken = default)
        {
            var best = world.Parts.Values
                .Where(state => state.Part.ItemId == itemId)
                .OrderBy(state => state.MissingSince is not null)
                .ThenBy(state => state.Part.PartNumber ?? int.MaxValue)
                .ThenBy(state => state.Part.Path, StringComparer.Ordinal)
                .FirstOrDefault();
            if (best is null)
            {
                return Task.FromResult(false);
            }

            world.Writes++;
            world.Parts.Remove(best.Part.Id);
            var item = world.Items[itemId];
            world.Items[itemId] = MediaItem.Create(item.Id, item.LibraryId, item.Kind, item.Title, item.DateAdded, item.ParentId, year: item.Year, rootId: best.Part.RootId, path: best.Part.Path).Value;
            world.FileStates[itemId] = new FileState { Size = best.Part.SizeBytes, ModifiedAt = best.Part.ModifiedAt, MissingSince = best.MissingSince };
            return Task.FromResult(true);
        }

        public Task<IReadOnlyList<RemovedContainer>> DeleteEmptyContainersAsync(Guid libraryId, CancellationToken cancellationToken = default)
        {
            var removed = new List<RemovedContainer>();
            while (world.Items.Values.FirstOrDefault(item => item.RootId is null && !world.Items.Values.Any(child => child.ParentId == item.Id)) is { } empty)
            {
                world.Items.Remove(empty.Id);
                world.Writes++;
                removed.Add(new RemovedContainer(empty.Id, empty.Kind));
            }

            return Task.FromResult<IReadOnlyList<RemovedContainer>>(removed);
        }

        public Task<IReadOnlyList<PendingStage>> ListDueStagesAsync(Guid libraryId, DateTimeOffset now, int maxAttempts, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PendingStage>>([.. world.FileStates
                .Where(pair => pair.Value.NextStage is not null && pair.Value.MissingSince is null && pair.Value.Attempts < maxAttempts && (pair.Value.RetryAt is null || pair.Value.RetryAt <= now))
                .Select(pair => new PendingStage(pair.Key, pair.Value.NextStage!.Value, pair.Value.Attempts))]);

        public Task SetStageAsync(Guid itemId, ScanPhase? nextStage, int attempts, string? failure, DateTimeOffset? retryAt, CancellationToken cancellationToken = default)
        {
            world.Writes++;
            var state = world.FileStates[itemId];
            (state.NextStage, state.Attempts, state.Error, state.RetryAt) = (nextStage, attempts, failure, retryAt);
            return Task.CompletedTask;
        }

        public Task<int> GetLookupAttemptsAsync(Guid itemId, CancellationToken cancellationToken = default) =>
            Task.FromResult(world.FileStates.TryGetValue(itemId, out var state) ? state.LookupAttempts : 0);

        public Task SetLookupAsync(Guid itemId, int attempts, DateTimeOffset? retryAt, CancellationToken cancellationToken = default)
        {
            world.Writes++;
            var state = world.FileStates[itemId];
            (state.LookupAttempts, state.LookupRetryAt) = (attempts, retryAt);
            return Task.CompletedTask;
        }

        public Task<int> RequeueDueLookupsAsync(Guid libraryId, DateTimeOffset now, CancellationToken cancellationToken = default)
        {
            var due = world.FileStates.Values
                .Where(state => state.NextStage is null && state.MissingSince is null && state.LookupRetryAt <= now)
                .ToList();
            foreach (var state in due)
            {
                (state.NextStage, state.Attempts, state.Error, state.RetryAt, state.LookupRetryAt) = (ScanPhase.FetchingMetadata, 0, null, null, null);
            }

            world.Writes += due.Count;
            return Task.FromResult(due.Count);
        }

        public Task<bool> QueueMetadataAsync(Guid itemId, CancellationToken cancellationToken = default)
        {
            if (!world.FileStates.TryGetValue(itemId, out var state))
            {
                return Task.FromResult(false);
            }

            world.Writes++;
            (state.NextStage, state.Attempts, state.Error, state.RetryAt, state.LookupAttempts, state.LookupRetryAt) = (ScanPhase.FetchingMetadata, 0, null, null, 0, null);
            return Task.FromResult(true);
        }

        public Task<int> QueueMetadataManyAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default)
        {
            var queued = 0;
            foreach (var itemId in itemIds)
            {
                if (world.FileStates.TryGetValue(itemId, out var state))
                {
                    world.Writes++;
                    queued++;
                    (state.NextStage, state.Attempts, state.Error, state.RetryAt, state.LookupAttempts, state.LookupRetryAt) = (ScanPhase.FetchingMetadata, 0, null, null, 0, null);
                }
            }

            return Task.FromResult(queued);
        }

        public Task<int> ResetStageFailuresAsync(Guid libraryId, CancellationToken cancellationToken = default)
        {
            var changed = 0;
            foreach (var state in world.FileStates.Values.Where(state => state.Attempts > 0))
            {
                (state.Attempts, state.RetryAt) = (0, null);
                changed++;
            }

            world.Writes += changed;
            return Task.FromResult(changed);
        }

        public Task<bool> MarkRootOfflineAsync(Guid rootId, DateTimeOffset since, CancellationToken cancellationToken = default)
        {
            if (world.RootOfflineSince.GetValueOrDefault(rootId) is not null)
            {
                return Task.FromResult(false);
            }

            world.Writes++;
            world.RootOfflineSince[rootId] = since;
            return Task.FromResult(true);
        }

        public Task MarkRootScannedAsync(Guid rootId, DateTimeOffset scannedAt, CancellationToken cancellationToken = default)
        {
            world.RootScannedAt[rootId] = scannedAt;
            return Task.CompletedTask;
        }

        public Task<bool> MarkRootOnlineAsync(Guid rootId, DateTimeOffset seenAt, CancellationToken cancellationToken = default)
        {
            if (world.RootOfflineSince.GetValueOrDefault(rootId) is null)
            {
                return Task.FromResult(false);
            }

            world.Writes++;
            world.RootOfflineSince[rootId] = null;
            return Task.FromResult(true);
        }
    }
}
