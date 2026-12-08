// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Items;
using Stratos.Core.Items.Queries;
using Stratos.Core.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Playback;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IScanStore"/> must have on every database provider (LIB-03, migration 0013). Each provider's
/// test project derives one class from it.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class ScanStoreContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _modified = new DateTimeOffset(2026, 10, 1, 8, 30, 15, TimeSpan.Zero).AddTicks(1230);
    private static readonly DateTimeOffset _now = new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that a saved file comes back with its facts, and that an item without a file row is listed with none.</summary>
    [Fact]
    public async Task SaveFileAsync_ThenListFiles_ReturnsFactsAndItemsWithoutRow()
    {
        // Arrange
        var store = await GetAsync<IScanStore>();
        var library = await SeedLibraryAsync();
        var root = library.Roots[0];
        var recorded = await SeedItemAsync(library.Id, root.Id);
        var unrecorded = await SeedItemAsync(library.Id, root.Id);

        // Act
        await store.SaveFileAsync(recorded.Id, 1234, _modified, ScanPhase.Probing, Cancel);
        var files = await store.ListFilesAsync(root.Id, Cancel);

        // Assert
        files.Should().BeEquivalentTo(
        [
            new ScannedFile(recorded.Id, recorded.Path!, 1234, _modified, null),
            new ScannedFile(unrecorded.Id, unrecorded.Path!, null, null, null),
        ]);
    }

    /// <summary>Verifies the missing marks: only unmarked items are counted, the first time is kept, and clearing counts too.</summary>
    [Fact]
    public async Task MarkMissingAsync_TwiceThenClear_CountsOnlyRealChanges()
    {
        // Arrange
        var store = await GetAsync<IScanStore>();
        var library = await SeedLibraryAsync();
        var root = library.Roots[0];
        var item = await SeedItemAsync(library.Id, root.Id);
        var withoutRow = await SeedItemAsync(library.Id, root.Id);
        await store.SaveFileAsync(item.Id, 10, _modified, null, Cancel);

        // Act
        var first = await store.MarkMissingAsync([item.Id, withoutRow.Id], _now, Cancel);
        var second = await store.MarkMissingAsync([item.Id], _now.AddDays(1), Cancel);
        var dueEarly = await store.ListMissingSinceBeforeAsync(root.Id, _now, Cancel);
        var dueLater = await store.ListMissingSinceBeforeAsync(root.Id, _now.AddHours(1), Cancel);
        var cleared = await store.ClearMissingAsync([item.Id, withoutRow.Id], Cancel);
        var clearedAgain = await store.ClearMissingAsync([item.Id], Cancel);

        // Assert
        first.Should().Be(2);
        second.Should().Be(0);
        dueEarly.Should().BeEmpty();
        dueLater.Should().BeEquivalentTo([item.Id, withoutRow.Id]);
        cleared.Should().Be(2);
        clearedAgain.Should().Be(0);
    }

    /// <summary>Verifies that saving a file again clears its missing mark and its stage failures.</summary>
    [Fact]
    public async Task SaveFileAsync_MissingItemWithFailures_ClearsBoth()
    {
        // Arrange
        var store = await GetAsync<IScanStore>();
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id, library.Roots[0].Id);
        await store.SaveFileAsync(item.Id, 10, _modified, ScanPhase.Probing, Cancel);
        await store.SetStageAsync(item.Id, ScanPhase.Probing, 3, "broken", _now.AddHours(1), Cancel);
        await store.MarkMissingAsync([item.Id], _now, Cancel);

        // Act
        await store.SaveFileAsync(item.Id, 20, _modified, ScanPhase.Probing, Cancel);
        var file = (await store.ListFilesAsync(library.Roots[0].Id, Cancel)).Single();
        var due = await store.ListDueStagesAsync(library.Id, _now, maxAttempts: 5, Cancel);

        // Assert
        file.MissingSince.Should().BeNull();
        file.SizeBytes.Should().Be(20);
        due.Should().Equal(new PendingStage(item.Id, ScanPhase.Probing, 0));
    }

    /// <summary>Verifies which stages are due: not before the retry time, not after too many attempts, not for missing items.</summary>
    [Fact]
    public async Task ListDueStagesAsync_MixedItems_ReturnsOnlyDueOnes()
    {
        // Arrange
        var store = await GetAsync<IScanStore>();
        var library = await SeedLibraryAsync();
        var root = library.Roots[0].Id;
        var fresh = await SeedItemAsync(library.Id, root);
        var waiting = await SeedItemAsync(library.Id, root);
        var retryDue = await SeedItemAsync(library.Id, root);
        var exhausted = await SeedItemAsync(library.Id, root);
        var missing = await SeedItemAsync(library.Id, root);
        var through = await SeedItemAsync(library.Id, root);
        foreach (var item in new[] { fresh, waiting, retryDue, exhausted, missing, through })
        {
            await store.SaveFileAsync(item.Id, 1, _modified, ScanPhase.Probing, Cancel);
        }

        await store.SetStageAsync(waiting.Id, ScanPhase.Probing, 1, "x", _now.AddMinutes(5), Cancel);
        await store.SetStageAsync(retryDue.Id, ScanPhase.FetchingMetadata, 2, "x", _now.AddMinutes(-5), Cancel);
        await store.SetStageAsync(exhausted.Id, ScanPhase.Probing, 5, "x", null, Cancel);
        await store.MarkMissingAsync([missing.Id], _now, Cancel);
        await store.SetStageAsync(through.Id, null, 0, null, null, Cancel);

        // Act
        var due = await store.ListDueStagesAsync(library.Id, _now, maxAttempts: 5, Cancel);
        var reset = await store.ResetStageFailuresAsync(library.Id, Cancel);
        var afterReset = await store.ListDueStagesAsync(library.Id, _now, maxAttempts: 5, Cancel);

        // Assert
        due.Should().BeEquivalentTo([new PendingStage(fresh.Id, ScanPhase.Probing, 0), new PendingStage(retryDue.Id, ScanPhase.FetchingMetadata, 2)]);
        reset.Should().Be(3);
        afterReset.Select(pending => pending.ItemId).Should().BeEquivalentTo([fresh.Id, waiting.Id, retryDue.Id, exhausted.Id]);
    }

    /// <summary>Verifies the lookup retry (GAPS #101): a due unmatched item goes back to the metadata stage once, a later one waits, and a manual refresh queues an item and forgets its count.</summary>
    [Fact]
    public async Task RequeueDueLookupsAsync_DueItems_GoBackToTheMetadataStage()
    {
        // Arrange
        var store = await GetAsync<IScanStore>();
        var library = await SeedLibraryAsync();
        var root = library.Roots[0].Id;
        var due = await SeedItemAsync(library.Id, root);
        var later = await SeedItemAsync(library.Id, root);
        var matched = await SeedItemAsync(library.Id, root);
        foreach (var item in new[] { due, later, matched })
        {
            await store.SaveFileAsync(item.Id, 1, _modified, null, Cancel);
        }

        await store.SetLookupAsync(due.Id, 2, _now.AddMinutes(-1), Cancel);
        await store.SetLookupAsync(later.Id, 1, _now.AddHours(1), Cancel);

        // Act
        var attempts = await store.GetLookupAttemptsAsync(due.Id, Cancel);
        var queued = await store.RequeueDueLookupsAsync(library.Id, _now, Cancel);
        var pending = await store.ListDueStagesAsync(library.Id, _now, maxAttempts: 5, Cancel);
        var again = await store.RequeueDueLookupsAsync(library.Id, _now, Cancel);
        var refreshed = await store.QueueMetadataAsync(later.Id, Cancel);
        var afterRefresh = await store.GetLookupAttemptsAsync(later.Id, Cancel);

        // Assert
        attempts.Should().Be(2);
        queued.Should().Be(1);
        pending.Should().Equal(new PendingStage(due.Id, ScanPhase.FetchingMetadata, 0));
        again.Should().Be(0);
        refreshed.Should().BeTrue();
        afterRefresh.Should().Be(0);
        (await store.ListDueStagesAsync(library.Id, _now, maxAttempts: 5, Cancel)).Select(each => each.ItemId).Should().BeEquivalentTo([due.Id, later.Id]);
        (await store.GetLookupAttemptsAsync(matched.Id, Cancel)).Should().Be(0);
    }

    /// <summary>
    /// Verifies that one call queues every item that has a file, forgets its lookup count, and skips an item without a
    /// file (a series), in every provider (GAPS #101 review R2).
    /// </summary>
    [Fact]
    public async Task QueueMetadataManyAsync_MixedItems_QueuesOnlyTheItemsWithFiles()
    {
        // Arrange
        var store = await GetAsync<IScanStore>();
        var library = await SeedLibraryAsync();
        var root = library.Roots[0].Id;
        var first = await SeedItemAsync(library.Id, root);
        var second = await SeedItemAsync(library.Id, root);
        var series = await SeedItemAsync(library.Id, root);
        foreach (var item in new[] { first, second })
        {
            await store.SaveFileAsync(item.Id, 1, _modified, null, Cancel);
        }

        await store.SetLookupAsync(first.Id, 2, _now.AddHours(1), Cancel);
        await store.SetLookupAsync(second.Id, 1, _now.AddHours(1), Cancel);

        // Act
        var queued = await store.QueueMetadataManyAsync([first.Id, second.Id, series.Id], Cancel);
        var pending = await store.ListDueStagesAsync(library.Id, _now, maxAttempts: 5, Cancel);
        var firstAttempts = await store.GetLookupAttemptsAsync(first.Id, Cancel);

        // Assert
        queued.Should().Be(2);
        firstAttempts.Should().Be(0);
        pending.Select(each => each.ItemId).Should().BeEquivalentTo([first.Id, second.Id]);
        pending.Should().OnlyContain(each => each.Stage == ScanPhase.FetchingMetadata);
        (await store.QueueMetadataManyAsync([], Cancel)).Should().Be(0);
    }

    /// <summary>Verifies that a container is found by parent, kind, title, and year, and that a missing year matches only no year.</summary>
    [Fact]
    public async Task FindContainerAsync_SeriesAndSeason_FindsExactMatchesOnly()
    {
        // Arrange
        var store = await GetAsync<IScanStore>();
        var library = await SeedLibraryAsync();
        var series = await AddContainerAsync(library.Id, ItemKind.Series, "Severance", 2022, null);
        var season = await AddContainerAsync(library.Id, ItemKind.Season, "Season 1", null, series.Id);

        // Act
        var foundSeries = await store.FindContainerAsync(library.Id, null, ItemKind.Series, "Severance", 2022, Cancel);
        var wrongYear = await store.FindContainerAsync(library.Id, null, ItemKind.Series, "Severance", null, Cancel);
        var foundSeason = await store.FindContainerAsync(library.Id, series.Id, ItemKind.Season, "Season 1", null, Cancel);
        var wrongParent = await store.FindContainerAsync(library.Id, null, ItemKind.Season, "Season 1", null, Cancel);

        // Assert
        foundSeries.Should().Be(series.Id);
        wrongYear.Should().BeNull();
        foundSeason.Should().Be(season.Id);
        wrongParent.Should().BeNull();
    }

    /// <summary>Verifies that empty containers go from the bottom up, and that a container with a file below it stays.</summary>
    [Fact]
    public async Task DeleteEmptyContainersAsync_EmptyChainAndUsedChain_RemovesOnlyTheEmptyOne()
    {
        // Arrange
        var store = await GetAsync<IScanStore>();
        var library = await SeedLibraryAsync();
        var emptySeries = await AddContainerAsync(library.Id, ItemKind.Series, "Gone", null, null);
        var emptySeason = await AddContainerAsync(library.Id, ItemKind.Season, "Season 1", null, emptySeries.Id);
        var usedSeries = await AddContainerAsync(library.Id, ItemKind.Series, "Kept", null, null);
        await SeedItemAsync(library.Id, library.Roots[0].Id, usedSeries.Id);

        // Act
        var removed = await store.DeleteEmptyContainersAsync(library.Id, Cancel);
        var again = await store.DeleteEmptyContainersAsync(library.Id, Cancel);

        // Assert
        removed.Should().Equal(new RemovedContainer(emptySeason.Id, ItemKind.Season), new RemovedContainer(emptySeries.Id, ItemKind.Series));
        again.Should().BeEmpty();
        (await (await GetAsync<IMediaItemRepository>()).GetByIdAsync(usedSeries.Id, Cancel)).Should().NotBeNull();
    }

    /// <summary>Verifies that a root changes state only when it really changes, so that a quiet scan writes nothing.</summary>
    [Fact]
    public async Task MarkRootOfflineAndOnline_Repeated_ReportOnlyRealChanges()
    {
        // Arrange
        var store = await GetAsync<IScanStore>();
        var library = await SeedLibraryAsync();
        var rootId = library.Roots[0].Id;

        // Act
        var onlineWhileOnline = await store.MarkRootOnlineAsync(rootId, _now, Cancel);
        var offline = await store.MarkRootOfflineAsync(rootId, _now, Cancel);
        var offlineAgain = await store.MarkRootOfflineAsync(rootId, _now.AddHours(1), Cancel);
        var online = await store.MarkRootOnlineAsync(rootId, _now.AddHours(2), Cancel);
        await using var connection = await OpenConnectionAsync();
        var state = await connection.QuerySingleAsync<RootState>(
            "SELECT offline_since, last_seen_at FROM library_roots WHERE id = @Id", new { Id = rootId });

        // Assert
        onlineWhileOnline.Should().BeFalse();
        offline.Should().BeTrue();
        offlineAgain.Should().BeFalse();
        online.Should().BeTrue();
        state.OfflineSince.Should().BeNull();
        state.LastSeenAt.Should().Be(_now.AddHours(2));
    }

    private async Task<MediaItem> AddContainerAsync(Guid libraryId, ItemKind kind, string title, int? year, Guid? parentId)
    {
        var item = MediaItem.Create(Guid.CreateVersion7(), libraryId, kind, title, _now, parentId, year: year).Value;
        (await (await GetAsync<IMediaItemRepository>()).AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        return item;
    }

    /// <summary>The reachability columns of a root.</summary>
    private sealed class RootState
    {
        /// <summary>Gets or sets when the root went offline.</summary>
        public DateTimeOffset? OfflineSince { get; set; }

        /// <summary>Gets or sets when the root was last seen coming back.</summary>
        public DateTimeOffset? LastSeenAt { get; set; }
    }

    /// <summary>Verifies that a further file is listed with its row, next to the main file, and that its facts and mark follow the same rules.</summary>
    [Fact]
    public async Task AddPartAsync_ThenListFilesAndMarks_BehavesLikeAMainFile()
    {
        // Arrange
        var store = await GetAsync<IScanStore>();
        var library = await SeedLibraryAsync();
        var root = library.Roots[0];
        var item = await SeedItemAsync(library.Id, root.Id);
        await store.SaveFileAsync(item.Id, 10, _modified, null, Cancel);
        var part = new ItemPart(Guid.CreateVersion7(), item.Id, root.Id, "film/cd2.mkv", 2, null, 99, _modified);

        // Act
        await store.AddPartAsync(part, Cancel);
        var listed = await store.ListFilesAsync(root.Id, Cancel);
        var marked = await store.MarkPartsMissingAsync([part.Id], _now, Cancel);
        var markedAgain = await store.MarkPartsMissingAsync([part.Id], _now.AddDays(1), Cancel);
        var dueEarly = await store.ListPartsMissingSinceBeforeAsync(root.Id, _now, Cancel);
        var due = await store.ListPartsMissingSinceBeforeAsync(root.Id, _now.AddHours(1), Cancel);
        var cleared = await store.ClearPartsMissingAsync([part.Id], Cancel);
        await store.SavePartAsync(part.Id, 123, _modified.AddHours(1), Cancel);
        var saved = (await store.ListFilesAsync(root.Id, Cancel)).Single(file => file.PartId is not null);
        var viewer = (await SeedAccountAsync()).Profiles[0].Id;
        var browse = await GetAsync<IItemBrowseQueries>();
        var film = await browse.GetAsync(item.Id, viewer, Cancel);
        Assert.NotNull(film);
        var partItem = await browse.GetAsync(part.Id, viewer, Cancel);
        Assert.NotNull(partItem);
        var ordinary = await browse.QueryAsync(new BrowseQuery { ParentId = item.Id, ProfileId = viewer, Recursive = true }, Cancel);
        var hidden = (await SeedAccountAsync(hasAllLibraries: false)).Profiles[0].Id;
        (await browse.GetAsync(part.Id, hidden, Cancel)).Should().BeNull();
        film.MoviePartCount.Should().Be(2);
        (partItem.Kind, partItem.ParentId, partItem.SizeBytes).Should().Be((ItemKind.MoviePart, item.Id, 123L));
        ordinary.Items.Should().BeEmpty();

        // Assert
        listed.Should().BeEquivalentTo(
        [
            new ScannedFile(item.Id, item.Path!, 10, _modified, null),
            new ScannedFile(item.Id, "film/cd2.mkv", 99, _modified, null, part.Id),
        ]);
        (marked, markedAgain, cleared).Should().Be((1, 0, 1));
        dueEarly.Should().BeEmpty();
        due.Should().Equal(new MissingPart(part.Id, item.Id));
        saved.Should().Be(new ScannedFile(item.Id, "film/cd2.mkv", 123, _modified.AddHours(1), null, part.Id));
    }

    /// <summary>Verifies that only an item with a file is found as the film a further file joins, and that a part row is deleted alone.</summary>
    [Fact]
    public async Task FindFileItemAsync_FilmWithFile_FoundButNotContainers()
    {
        // Arrange
        var store = await GetAsync<IScanStore>();
        var library = await SeedLibraryAsync();
        var film = await SeedItemAsync(library.Id, library.Roots[0].Id, title: "Heat");
        var container = await SeedItemAsync(library.Id, title: "Heat");

        // Act
        var found = await store.FindFileItemAsync(library.Id, film.ParentId, film.Kind, "Heat", film.Year, Cancel);
        var none = await store.FindFileItemAsync(library.Id, film.ParentId, film.Kind, "Other", film.Year, Cancel);

        // Assert
        found.Should().Be(film.Id);
        none.Should().BeNull();
        container.RootId.Should().BeNull();
    }

    /// <summary>Verifies that deleting a part row leaves the item, that deleting the item takes its parts, and that deleting twice says so.</summary>
    [Fact]
    public async Task DeletePartAsync_ThenDeleteItem_RemovesRowsAlone()
    {
        // Arrange
        var store = await GetAsync<IScanStore>();
        var items = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var root = library.Roots[0];
        var item = await SeedItemAsync(library.Id, root.Id);
        var first = new ItemPart(Guid.CreateVersion7(), item.Id, root.Id, "a/cd1.mkv", 1, null, 1, _modified);
        var second = new ItemPart(Guid.CreateVersion7(), item.Id, root.Id, "a/cd2.mkv", 2, "4K", 1, _modified);
        await store.AddPartAsync(first, Cancel);
        await store.AddPartAsync(second, Cancel);

        // Act
        var deleted = await store.DeletePartAsync(first.Id, Cancel);
        var deletedAgain = await store.DeletePartAsync(first.Id, Cancel);
        var afterPart = (await store.ListFilesAsync(root.Id, Cancel)).Count;
        await items.DeleteAsync(item.Id, Cancel);

        // Assert
        (deleted, deletedAgain).Should().Be((true, false));
        afterPart.Should().Be(2, "the item and the second part");
        (await store.ListFilesAsync(root.Id, Cancel)).Should().BeEmpty();
    }

    /// <summary>Verifies the total film duration, scanner repair, and removal of the projection when a scan row or film is deleted.</summary>
    [Fact]
    public async Task MoviePart_RepairsMissingPlaybackRowAndFollowsTheScanLifetime()
    {
        var store = await GetAsync<IScanStore>();
        var items = await GetAsync<IMediaItemRepository>();
        var browse = await GetAsync<IItemBrowseQueries>();
        var library = await SeedLibraryAsync();
        var profile = (await SeedAccountAsync()).Profiles[0].Id;
        var root = library.Roots[0];
        var film = await SeedItemAsync(library.Id, root.Id, title: "First");
        var other = await SeedItemAsync(library.Id, root.Id, title: "Other");
        (await items.UpdateAsync(film.WithDuration(100_000).Value, Cancel)).IsSuccess.Should().BeTrue();
        (await items.UpdateAsync(other.WithDuration(120_000).Value, Cancel)).IsSuccess.Should().BeTrue();
        var part = new ItemPart(Guid.CreateVersion7(), film.Id, root.Id, "second.mkv", 2, null, 2, _modified);
        await store.AddPartAsync(part, Cancel);
        var playable = await items.GetByIdAsync(part.Id, Cancel);
        Assert.NotNull(playable);
        (await store.QueueMetadataAsync(part.Id, Cancel)).Should().BeFalse();
        (await store.QueueMetadataManyAsync([part.Id], Cancel)).Should().Be(0);
        await store.SetStageAsync(part.Id, null, 0, null, null, Cancel);
        await store.SetLookupAsync(part.Id, 1, _now.AddMinutes(-1), Cancel);
        (await store.RequeueDueLookupsAsync(library.Id, _now, Cancel)).Should().Be(0);
        (await items.UpdateAsync(playable.WithDuration(50_000).Value, Cancel)).IsSuccess.Should().BeTrue();

        var query = new BrowseQuery { ParentId = library.Id, ProfileId = profile, Sort = [new BrowseSort(BrowseSortField.Duration)] };
        var sorted = await browse.QueryAsync(query, Cancel);
        sorted.Items.Select(item => (item.Id, item.DurationMs)).Should().Equal((other.Id, 120_000L), (film.Id, 150_000L));
        var summaries = await (await GetAsync<IMediaItemQueries>()).ListByLibraryAsync(library.Id, profile, new PageRequest(1, 10), Cancel);
        summaries.Items.Single(item => item.Id == film.Id).DurationMs.Should().Be(150_000);
        (await (await GetAsync<IUnratedItemQueries>()).ListAsync(new PageRequest(1, 100), Cancel)).Items.Should().NotContain(item => item.Id == part.Id);

        (await items.DeleteAsync(part.Id, Cancel)).Should().BeTrue();
        (await items.GetByIdAsync(part.Id, Cancel)).Should().BeNull();
        (await store.ListFilesAsync(root.Id, Cancel)).Should().ContainSingle(file => file.PartId == part.Id);
        var repaired = await items.GetByIdAsync(part.Id, Cancel);
        Assert.NotNull(repaired);
        (repaired.Kind, repaired.ParentId, repaired.Path).Should().Be((ItemKind.MoviePart, film.Id, part.Path));
        (await store.ListDueStagesAsync(library.Id, _now, 3, Cancel)).Should().Contain(stage => stage.ItemId == part.Id && stage.Stage == ScanPhase.Probing);

        (await store.DeletePartAsync(part.Id, Cancel)).Should().BeTrue();
        (await items.GetByIdAsync(part.Id, Cancel)).Should().BeNull();
        (await store.ListFilesAsync(root.Id, Cancel)).Should().NotContain(file => file.PartId == part.Id);

        await store.AddPartAsync(part, Cancel);
        (await items.DeleteAsync(film.Id, Cancel)).Should().BeTrue();
        (await items.GetByIdAsync(part.Id, Cancel)).Should().BeNull();
        (await store.ListFilesAsync(root.Id, Cancel)).Should().NotContain(file => file.ItemId == film.Id || file.PartId == part.Id);
    }

    /// <summary>Verifies that promoting makes the best part the main file: one that is there before one that is missing, then the lowest number.</summary>
    [Fact]
    public async Task PromoteFirstPartAsync_PartsLeft_MovesTheBestOneIntoTheItem()
    {
        // Arrange
        var store = await GetAsync<IScanStore>();
        var items = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var root = library.Roots[0];
        var item = await SeedItemAsync(library.Id, root.Id);
        await store.SaveFileAsync(item.Id, 10, _modified, null, Cancel);
        var missing = new ItemPart(Guid.CreateVersion7(), item.Id, root.Id, "a/cd1.mkv", 1, null, 1, _modified);
        var third = new ItemPart(Guid.CreateVersion7(), item.Id, root.Id, "a/cd3.mkv", 3, null, 3, _modified);
        var second = new ItemPart(Guid.CreateVersion7(), item.Id, root.Id, "a/cd2.mkv", 2, null, 2, _modified.AddHours(2));
        foreach (var part in new[] { missing, third, second })
        {
            await store.AddPartAsync(part, Cancel);
        }

        await store.MarkPartsMissingAsync([missing.Id], _now, Cancel);
        var playable = await items.GetByIdAsync(second.Id, Cancel);
        Assert.NotNull(playable);
        (await items.UpdateAsync(playable.WithDuration(50_000).Value, Cancel)).IsSuccess.Should().BeTrue();
        (await items.ReplaceStreamsAsync(second.Id, [MediaStream.Create(0, MediaStreamKind.Video, "h264").Value], Cancel)).IsSuccess.Should().BeTrue();

        // Act
        var first = await store.PromoteFirstPartAsync(item.Id, Cancel);
        var files = await store.ListFilesAsync(root.Id, Cancel);
        var reloaded = await items.GetByIdAsync(item.Id, Cancel);
        await store.DeletePartAsync(missing.Id, Cancel);
        await store.DeletePartAsync(third.Id, Cancel);
        var last = await store.PromoteFirstPartAsync(item.Id, Cancel);

        // Assert
        first.Should().BeTrue();
        reloaded!.Path.Should().Be("a/cd2.mkv");
        reloaded.DurationMs.Should().Be(50_000);
        var browse = await GetAsync<IItemBrowseQueries>();
        var profile = (await SeedAccountAsync()).Profiles[0].Id;
        var promoted = await browse.GetAsync(item.Id, profile, Cancel);
        Assert.NotNull(promoted);
        promoted.Streams.Should().ContainSingle().Which.Codec.Should().Be("h264");
        files.Should().BeEquivalentTo(
        [
            new ScannedFile(item.Id, "a/cd2.mkv", 2, _modified.AddHours(2), null),
            new ScannedFile(item.Id, "a/cd1.mkv", 1, _modified, _now, missing.Id),
            new ScannedFile(item.Id, "a/cd3.mkv", 3, _modified, null, third.Id),
        ]);
        last.Should().BeFalse("no part is left");
        (await items.GetByIdAsync(second.Id, Cancel)).Should().BeNull();
        (await items.GetByIdAsync(third.Id, Cancel)).Should().BeNull();
    }
}
