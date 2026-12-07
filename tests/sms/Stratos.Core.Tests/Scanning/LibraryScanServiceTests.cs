// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Tests.Scanning;

/// <summary>Tests the library scan (LIB-03.1, 03.3, 03.6) against an in-memory world that counts every write.</summary>
public sealed class LibraryScanServiceTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that the numbers of the resolver are stored on the episode and on the season it created.</summary>
    [Fact]
    public async Task ScanAsync_EpisodeWithNumbers_StoresEpisodeAndSeasonNumbers()
    {
        // Arrange
        var world = new ScanWorld("/media");
        world.AddFile("Severance/Season 2/S02E07.mkv");

        // Act
        await world.CreateService().ScanAsync(new ScanRequest(world.Library.Id), Cancel);

        // Assert
        world.ItemAt("Severance/Season 2/S02E07.mkv").IndexNumber.Should().Be(7);
        world.Items.Values.Single(item => item.Kind == ItemKind.Season).IndexNumber.Should().Be(2);
        world.Items.Values.Single(item => item.Kind == ItemKind.Series).IndexNumber.Should().BeNull();
    }

    /// <summary>Verifies that a first scan creates movies, and episodes below one series and one season, and skips what the plugin skips.</summary>
    [Fact]
    public async Task ScanAsync_NewFiles_CreatesItemsWithTheirParents()
    {
        // Arrange
        var world = new ScanWorld("/media");
        world.AddFile("Dune (2021)/Dune (2021).mkv");
        world.AddFile("Severance/Season 1/S01E01.mkv");
        world.AddFile("Severance/Season 1/S01E02.mkv");
        world.AddFile("Severance/Season 1/notes.txt");
        world.AddFile("bad-name.mkv");

        // Act
        var result = await world.CreateService().ScanAsync(new ScanRequest(world.Library.Id), Cancel);

        // Assert
        result.Value.Should().BeEquivalentTo(new ScanSummary(3, 0, 0, 0, 0, 1, [], [], 0, []));
        var series = world.Items.Values.Single(item => item.Kind == ItemKind.Series);
        var season = world.Items.Values.Single(item => item.Kind == ItemKind.Season);
        season.ParentId.Should().Be(series.Id);
        world.ItemAt("Severance/Season 1/S01E01.mkv").ParentId.Should().Be(season.Id);
        world.ItemAt("Severance/Season 1/S01E02.mkv").ParentId.Should().Be(season.Id);
        world.ItemAt("Dune (2021)/Dune (2021).mkv").Should().Match<MediaItem>(item => item.Kind == ItemKind.Movie && item.RootId == world.Roots[0].Id);
        world.Events.OfType<ItemAdded>().Should().HaveCount(5, "three files and two parents");
        world.Events.OfType<LibraryScanProgressed>().Last().Phase.Should().Be(ScanPhase.Completed);
    }

    /// <summary>Verifies the acceptance rule: a rescan with no changes does zero writes (and sends no item events).</summary>
    [Fact]
    public async Task ScanAsync_RescanWithoutChanges_WritesNothing()
    {
        // Arrange
        var world = new ScanWorld("/media");
        world.AddFile("Dune (2021)/Dune (2021).mkv");
        world.AddFile("Severance/Season 1/S01E01.mkv");
        var service = world.CreateService();
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        world.Writes = 0;
        world.Events.Clear();

        // Act
        var result = await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);

        // Assert
        world.Writes.Should().Be(0);
        result.Value.Should().BeEquivalentTo(new ScanSummary(0, 0, 0, 0, 0, 0, [], [], 0, []));
        world.Events.Should().AllBeOfType<LibraryScanProgressed>();
    }

    /// <summary>Verifies that the end of a whole-root scan is recorded for the root, and a scan of one folder is not (GAPS #49).</summary>
    [Fact]
    public async Task ScanAsync_WholeRootThenFolder_RecordsOnlyTheWholeRootScan()
    {
        // Arrange
        var world = new ScanWorld("/media");
        world.AddFile("Films/a.mkv");
        var service = world.CreateService();

        // Act
        await service.ScanAsync(new ScanRequest(world.Library.Id, ScanMode.Incremental, false, world.Roots[0].Id, "Films"), Cancel);
        var afterFolder = world.RootScannedAt.Count;
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);

        // Assert
        afterFolder.Should().Be(0);
        world.RootScannedAt.Should().ContainKey(world.Roots[0].Id);
    }

    /// <summary>Verifies that a file whose size or time changed is updated, and that a full scan sends unchanged files through again.</summary>
    [Fact]
    public async Task ScanAsync_ChangedFileAndFullScan_UpdatesThem()
    {
        // Arrange
        var world = new ScanWorld("/media");
        world.AddFile("a.mkv");
        world.AddFile("b.mkv");
        var service = world.CreateService();
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        world.AddFile("a.mkv", size: 2000);

        // Act
        var incremental = await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        var full = await service.ScanAsync(new ScanRequest(world.Library.Id, ScanMode.Full), Cancel);

        // Assert
        incremental.Value.Updated.Should().Be(1);
        world.FileStates[world.ItemAt("a.mkv").Id].Size.Should().Be(2000);
        full.Value.Updated.Should().Be(2);
    }

    /// <summary>Verifies GAPS #24: an entry longer than the storage limit is counted as skipped and named once, and the rest of the scan goes on.</summary>
    [Fact]
    public async Task ScanAsync_PathLongerThanStorageLimit_CountsItAsSkippedAndKeepsTheRest()
    {
        // Arrange
        var world = new ScanWorld("/media");
        var longFolder = string.Concat(Enumerable.Repeat("abcdefghij/", 420));
        world.AddFile($"{longFolder}movie.mkv");
        world.AddFile("Dune (2021)/Dune (2021).mkv");

        // Act
        var result = await world.CreateService().ScanAsync(new ScanRequest(world.Library.Id), Cancel);

        // Assert
        result.Value.Skipped.Should().Be(1);
        result.Value.Added.Should().Be(1);
        var shortened = result.Value.SkippedPaths.Should().ContainSingle().Which;
        shortened.Length.Should().BeLessThan(200, "the log never shows the full path");
        shortened.Should().Contain("characters)");
    }

    /// <summary>Verifies the log form of a path: a path of 80 characters or fewer stays whole, a longer one keeps its first and last 40 characters and its length.</summary>
    /// <param name="middle">The characters between the 40-character head and tail of the path.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4016)]
    public void ShortenForLog_PathOfAnyLength_KeepsTheEndsAndTheLength(int middle)
    {
        // Arrange
        var path = new string('a', 40) + new string('m', middle) + new string('z', 40);

        // Act
        var shortened = LibraryScanService.ShortenForLog(path);

        // Assert
        var expected = middle == 0 ? path : $"{new string('a', 40)}…{new string('z', 40)} ({path.Length} characters)";
        shortened.Should().Be(expected);
    }

    /// <summary>Verifies that a file time is stored to the microsecond, so that the next scan compares equal.</summary>
    [Fact]
    public void ToStoredPrecision_TimeWithTicks_DropsBelowMicroseconds()
    {
        // Arrange
        var time = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero).AddTicks(1237);

        // Act
        var stored = LibraryScanService.ToStoredPrecision(time);

        // Assert
        stored.Should().Be(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero).AddTicks(1230));
    }

    /// <summary>Verifies the grace period: a removed file is marked missing, kept while the period runs, and deleted after it, with its empty parents.</summary>
    [Fact]
    public async Task ScanAsync_FileRemoved_MarksMissingThenDeletesAfterGracePeriod()
    {
        // Arrange
        var world = new ScanWorld("/media");
        for (var i = 0; i < 10; i++)
        {
            world.AddFile($"movie-{i}.mkv");
        }

        world.AddFile("Severance/Season 1/S01E01.mkv");
        var service = world.CreateService();
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        var episode = world.ItemAt("Severance/Season 1/S01E01.mkv");
        world.Files["/media"].Remove("Severance/Season 1/S01E01.mkv");

        // Act
        var marked = await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        world.Clock.Now += TimeSpan.FromDays(6);
        var stillKept = await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        world.Clock.Now += TimeSpan.FromDays(2);
        var deleted = await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);

        // Assert
        marked.Value.MarkedMissing.Should().Be(1);
        stillKept.Value.MarkedMissing.Should().Be(0);
        stillKept.Value.Removed.Should().Be(0);
        world.Items.Should().NotContainKey(episode.Id);
        deleted.Value.Removed.Should().Be(3, "the episode, then its empty season and series");
        world.Items.Values.Should().OnlyContain(item => item.Kind == ItemKind.Movie);
        world.Events.OfType<ItemRemoved>().Should().HaveCount(3);
    }

    /// <summary>Verifies that a file that comes back before the grace period ends keeps its item.</summary>
    [Fact]
    public async Task ScanAsync_MissingFileReturns_ClearsTheMarkAndKeepsTheItem()
    {
        // Arrange
        var world = new ScanWorld("/media");
        for (var i = 0; i < 10; i++)
        {
            world.AddFile($"movie-{i}.mkv");
        }

        var service = world.CreateService();
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        var item = world.ItemAt("movie-3.mkv");
        var file = world.Files["/media"]["movie-3.mkv"];
        world.Files["/media"].Remove("movie-3.mkv");
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        world.Files["/media"]["movie-3.mkv"] = file;

        // Act
        var result = await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);

        // Assert
        result.Value.Returned.Should().Be(1);
        world.FileStates[item.Id].MissingSince.Should().BeNull();
        world.ItemAt("movie-3.mkv").Id.Should().Be(item.Id);
    }

    /// <summary>Verifies the acceptance rule: an unmounted root (unreachable) deletes nothing and marks nothing missing.</summary>
    [Fact]
    public async Task ScanAsync_RootOffline_ChangesNothingAndRaisesAnAlert()
    {
        // Arrange
        var world = new ScanWorld("/media");
        world.AddFile("a.mkv");
        var service = world.CreateService();
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        world.OfflineLocations.Add("/media");

        // Act
        var result = await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        world.Clock.Now += TimeSpan.FromDays(30);
        var monthLater = await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);

        // Assert
        result.Value.OfflineRoots.Should().Equal(world.Roots[0].Id);
        result.Value.MarkedMissing.Should().Be(0);
        monthLater.Value.Removed.Should().Be(0);
        world.FileStates.Values.Should().OnlyContain(state => state.MissingSince == null);
        world.Events.OfType<LibraryRootOffline>().Should().ContainSingle("the second scan finds the root offline already")
            .Which.HeldBack.Should().BeFalse();
    }

    /// <summary>Verifies the acceptance rule of 03.6: emptying a root's folder does not start the grace period for its items.</summary>
    [Fact]
    public async Task ScanAsync_RootFolderEmptied_HoldsTheRootBack()
    {
        // Arrange
        var world = new ScanWorld("/media");
        world.AddFile("a.mkv");
        world.AddFile("b.mkv");
        var service = world.CreateService();
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        world.Files["/media"].Clear();

        // Act
        var result = await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);

        // Assert
        result.Value.HeldBackRoots.Should().Equal(world.Roots[0].Id);
        result.Value.MarkedMissing.Should().Be(0);
        world.FileStates.Values.Should().OnlyContain(state => state.MissingSince == null);
        world.Events.OfType<LibraryRootOffline>().Should().ContainSingle()
            .Which.Should().Match<LibraryRootOffline>(alert => alert.HeldBack && alert.MissingCount == 2 && alert.KnownCount == 2);
        world.RootOfflineSince[world.Roots[0].Id].Should().NotBeNull();
    }

    /// <summary>Verifies the share rule: more than 20 % and at least 10 items at once is held back; the admin can accept it.</summary>
    [Fact]
    public async Task ScanAsync_ManyFilesGone_HoldsBackUntilAccepted()
    {
        // Arrange
        var world = new ScanWorld("/media");
        for (var i = 0; i < 40; i++)
        {
            world.AddFile($"movie-{i:00}.mkv");
        }

        var service = world.CreateService();
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        for (var i = 0; i < 10; i++)
        {
            world.Files["/media"].Remove($"movie-{i:00}.mkv");
        }

        // Act
        var heldBack = await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        var accepted = await service.ScanAsync(new ScanRequest(world.Library.Id, AcceptMassMissing: true), Cancel);

        // Assert
        heldBack.Value.HeldBackRoots.Should().ContainSingle();
        heldBack.Value.MarkedMissing.Should().Be(0);
        accepted.Value.HeldBackRoots.Should().BeEmpty();
        accepted.Value.MarkedMissing.Should().Be(10);
        world.RootOfflineSince[world.Roots[0].Id].Should().BeNull("an accepted scan brings the root back online");
    }

    /// <summary>Verifies that deleting a few files of a small library is not mistaken for an unmounted share.</summary>
    [Fact]
    public async Task ScanAsync_FewFilesGoneFromSmallRoot_MarksThemMissing()
    {
        // Arrange
        var world = new ScanWorld("/media");
        world.AddFile("a.mkv");
        world.AddFile("b.mkv");
        world.AddFile("c.mkv");
        var service = world.CreateService();
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        world.Files["/media"].Remove("a.mkv");

        // Act
        var result = await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);

        // Assert
        result.Value.HeldBackRoots.Should().BeEmpty();
        result.Value.MarkedMissing.Should().Be(1);
    }

    /// <summary>Verifies that the items below a folder that cannot be read are left alone, while the rest of the root is scanned.</summary>
    [Fact]
    public async Task ScanAsync_UnreadableFolder_KeepsItsItems()
    {
        // Arrange
        var world = new ScanWorld("/media");
        world.AddFile("locked/a.mkv");
        world.AddFile("open/b.mkv");
        var service = world.CreateService();
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        world.UnreadableFolders.Add("/media|locked");
        world.AddFile("open/c.mkv");

        // Act
        var result = await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);

        // Assert
        result.Value.Added.Should().Be(1);
        result.Value.MarkedMissing.Should().Be(0);
    }

    /// <summary>Verifies that a scan limited to one folder of one root looks at nothing else.</summary>
    [Fact]
    public async Task ScanAsync_FolderOnly_LeavesTheRestOfTheRootAlone()
    {
        // Arrange
        var world = new ScanWorld("/media");
        for (var i = 0; i < 10; i++)
        {
            world.AddFile($"other/movie-{i}.mkv");
        }

        world.AddFile("new/a.mkv");
        var service = world.CreateService();
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        world.Files["/media"].Remove("other/movie-0.mkv");
        world.AddFile("new/b.mkv");

        // Act
        var result = await service.ScanAsync(new ScanRequest(world.Library.Id, RootId: world.Roots[0].Id, Folder: "new"), Cancel);

        // Assert
        result.Value.Added.Should().Be(1);
        result.Value.MarkedMissing.Should().Be(0, "other/ is outside the folder");
    }

    /// <summary>Verifies the request checks: an unknown library, a folder without a root, and a folder with '..'.</summary>
    [Fact]
    public async Task ScanAsync_InvalidRequests_ReturnErrors()
    {
        // Arrange
        var world = new ScanWorld("/media");
        var service = world.CreateService();

        // Act
        var unknown = await service.ScanAsync(new ScanRequest(Guid.CreateVersion7()), Cancel);
        var noRoot = await service.ScanAsync(new ScanRequest(world.Library.Id, Folder: "x"), Cancel);
        var traversal = await service.ScanAsync(new ScanRequest(world.Library.Id, RootId: world.Roots[0].Id, Folder: "../etc"), Cancel);
        var otherRoot = await service.ScanAsync(new ScanRequest(world.Library.Id, RootId: Guid.CreateVersion7()), Cancel);

        // Assert
        unknown.Error.Code.Should().Be("library.notFound");
        noRoot.Error.Should().Be(ScanErrors.FolderInvalid);
        traversal.Error.Should().Be(ScanErrors.FolderInvalid);
        otherRoot.Error.Code.Should().Be("scan.rootNotFound");
    }

    /// <summary>Verifies that one offline root does not stop the other roots of the library.</summary>
    [Fact]
    public async Task ScanAsync_OneOfTwoRootsOffline_ScansTheOther()
    {
        // Arrange
        var world = new ScanWorld("/nas", "/local");
        world.AddFile("a.mkv", rootIndex: 0);
        world.AddFile("b.mkv", rootIndex: 1);
        world.OfflineLocations.Add("/nas");

        // Act
        var result = await world.CreateService().ScanAsync(new ScanRequest(world.Library.Id), Cancel);

        // Assert
        result.Value.Added.Should().Be(1);
        result.Value.OfflineRoots.Should().Equal(world.Roots[0].Id);
    }

    /// <summary>Verifies the pipeline (03.2): every stage runs in order, a failing stage is retried later for that item alone, and a full scan retries at once.</summary>
    [Fact]
    public async Task ScanAsync_WithStages_RunsThemAndRetriesFailuresPerItem()
    {
        // Arrange
        var world = new ScanWorld("/media");
        var probe = new RecordingStage(ScanPhase.Probing);
        var metadata = new RecordingStage(ScanPhase.FetchingMetadata) { FailFor = "broken-meta" };
        world.Stages.AddRange([metadata, probe]);
        world.AddFile("good.mkv");
        world.AddFile("broken-meta.mkv");
        var service = world.CreateService();
        var start = world.Clock.Now;

        // Act
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        var good = world.FileStates[world.ItemAt("good.mkv").Id];
        var bad = world.FileStates[world.ItemAt("broken-meta.mkv").Id];
        var badAfterFirst = (bad.NextStage, bad.Attempts, bad.RetryAt);
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        var attemptsWhileWaiting = bad.Attempts;
        world.Clock.Now += TimeSpan.FromMinutes(1);
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        var attemptsAfterWait = bad.Attempts;

        // Assert
        probe.Seen.Should().BeEquivalentTo(["good", "broken-meta"]);
        good.NextStage.Should().BeNull();
        badAfterFirst.Should().Be((ScanPhase.FetchingMetadata, 1, start + TimeSpan.FromMinutes(1)));
        attemptsWhileWaiting.Should().Be(1, "the retry waits a minute");
        attemptsAfterWait.Should().Be(2);
        bad.Error.Should().Be("metadata broke");
        probe.Seen.Should().HaveCount(2, "a retry of metadata does not probe again");
    }

    /// <summary>Verifies that two stages of one phase (one per media type) both run, in registration order, and that a failure of the second retries the phase.</summary>
    [Fact]
    public async Task ScanAsync_TwoStagesOfOnePhase_RunBothAndRetryTogether()
    {
        // Arrange
        var world = new ScanWorld("/media");
        var videoImages = new RecordingStage(ScanPhase.FetchingImages);
        var musicImages = new RecordingStage(ScanPhase.FetchingImages) { FailFor = "cover" };
        var probe = new RecordingStage(ScanPhase.Probing);
        world.Stages.AddRange([videoImages, musicImages, probe]);
        world.AddFile("film.mkv");
        world.AddFile("cover.mkv");
        var service = world.CreateService();

        // Act
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        var failed = world.FileStates[world.ItemAt("cover.mkv").Id];
        world.Clock.Now += TimeSpan.FromMinutes(1);
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);

        // Assert
        musicImages.Seen.Should().BeEquivalentTo(["film", "cover", "cover"]);
        videoImages.Seen.Should().BeEquivalentTo(["film", "cover", "cover"], "the stage before the failed one runs again with it");
        probe.Seen.Should().HaveCount(2, "a retry starts at the failed phase");
        failed.NextStage.Should().Be(ScanPhase.FetchingImages);
        world.FileStates[world.ItemAt("film.mkv").Id].NextStage.Should().BeNull();
    }

    /// <summary>Verifies that a stage that throws is kept to its item instead of stopping the scan.</summary>
    [Fact]
    public async Task ScanAsync_StageThrows_RecordsTheFailureAndGoesOn()
    {
        // Arrange
        var world = new ScanWorld("/media");
        world.Stages.Add(new RecordingStage(ScanPhase.Probing) { ThrowFor = "a" });
        world.AddFile("a.mkv");
        world.AddFile("b.mkv");

        // Act
        var result = await world.CreateService().ScanAsync(new ScanRequest(world.Library.Id), Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        world.FileStates[world.ItemAt("a.mkv").Id].Error.Should().Be(ScanErrors.StageFailed.Message);
        world.FileStates[world.ItemAt("b.mkv").Id].NextStage.Should().BeNull();
    }

    private sealed class RecordingStage(ScanPhase phase) : IScanStage
    {
        public ScanPhase Phase { get; } = phase;

        public List<string> Seen { get; } = [];

        public string? FailFor { get; init; }

        public string? ThrowFor { get; init; }

        public Task<Result> RunAsync(Library library, MediaItem item, CancellationToken cancellationToken = default)
        {
            Seen.Add(item.Title);
            if (item.Title == ThrowFor)
            {
                throw new InvalidOperationException("Stage bug.");
            }

            return Task.FromResult(item.Title == FailFor ? Result.Failure(Error.Unexpected("test.failed", "metadata broke")) : Result.Success());
        }
    }

    /// <summary>Verifies that the parts and versions of a film are one item with further files, and that a quiet rescan writes nothing.</summary>
    [Fact]
    public async Task ScanAsync_PartsAndVersionsOfOneFilm_JoinOneItem()
    {
        // Arrange
        var world = new ScanWorld("/media");
        world.AddFile("Heat/Heat cd1.mkv");
        world.AddFile("Heat/Heat cd2.mkv");
        world.AddFile("Heat/Heat - Director's Cut.mkv");
        world.AddFile("Dune.mkv");
        var service = world.CreateService();

        // Act
        var first = await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        var writes = world.Writes;
        var second = await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);

        // Assert
        first.Value.Added.Should().Be(2, "Heat and Dune");
        first.Value.Updated.Should().Be(2, "the second part and the version joined Heat");
        world.Items.Values.Select(item => item.Title).Should().BeEquivalentTo(["Heat", "Dune"]);
        var heat = world.Items.Values.Single(item => item.Title == "Heat");
        heat.Path.Should().Be("Heat/Heat - Director's Cut.mkv", "the first file in path order is the main file");
        world.Parts.Values.Select(state => (state.Part.ItemId, state.Part.Path, state.Part.PartNumber, state.Part.VersionName)).Should().BeEquivalentTo(
        [
            (heat.Id, "Heat/Heat cd1.mkv", (int?)1, (string?)null),
            (heat.Id, "Heat/Heat cd2.mkv", (int?)2, (string?)null),
        ]);
        second.Value.Should().BeEquivalentTo(new ScanSummary(0, 0, 0, 0, 0, 0, [], [], 0, []));
        world.Writes.Should().Be(writes, "a rescan without changes writes nothing");
    }

    /// <summary>Verifies that a part that appears in a later scan joins the item that is there, and that a changed part is saved alone.</summary>
    [Fact]
    public async Task ScanAsync_PartAppearsLater_JoinsTheExistingItem()
    {
        // Arrange
        var world = new ScanWorld("/media");
        world.AddFile("Heat cd1.mkv");
        var service = world.CreateService();
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        world.AddFile("Heat cd2.mkv");

        // Act
        var joined = await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        world.AddFile("Heat cd2.mkv", size: 5000);
        var changed = await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);

        // Assert
        joined.Value.Should().BeEquivalentTo(new ScanSummary(0, 1, 0, 0, 0, 0, [], [], 0, []));
        changed.Value.Updated.Should().Be(1);
        world.Items.Should().ContainSingle();
        world.Parts.Values.Single().Part.SizeBytes.Should().Be(5000);
    }

    /// <summary>Verifies that a part whose file is gone leaves alone, after the grace period, and that the item stays.</summary>
    [Fact]
    public async Task ScanAsync_PartRemoved_DeletesOnlyThePartAfterGracePeriod()
    {
        // Arrange
        var world = new ScanWorld("/media");
        AddFillers(world);
        world.AddFile("Heat cd1.mkv");
        world.AddFile("Heat cd2.mkv");
        var service = world.CreateService();
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        world.Files["/media"].Remove("Heat cd2.mkv");

        // Act
        var marked = await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        world.Clock.Now += TimeSpan.FromDays(6);
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        var partKept = world.Parts.Count;
        world.Clock.Now += TimeSpan.FromDays(2);
        var deleted = await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);

        // Assert
        marked.Value.MarkedMissing.Should().Be(1);
        partKept.Should().Be(1);
        world.Parts.Should().BeEmpty();
        deleted.Value.Removed.Should().Be(0);
        world.ItemAt("Heat cd1.mkv").Title.Should().Be("Heat");
    }

    /// <summary>Verifies that a part that comes back before the grace period keeps its row.</summary>
    [Fact]
    public async Task ScanAsync_PartReturns_ClearsItsMark()
    {
        // Arrange
        var world = new ScanWorld("/media");
        AddFillers(world);
        world.AddFile("Heat cd1.mkv");
        world.AddFile("Heat cd2.mkv");
        var service = world.CreateService();
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        world.Files["/media"].Remove("Heat cd2.mkv", out var gone);
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        world.Files["/media"]["Heat cd2.mkv"] = gone;

        // Act
        var returned = await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);

        // Assert
        returned.Value.Returned.Should().Be(1);
        world.Parts.Values.Single().MissingSince.Should().BeNull();
    }

    /// <summary>Verifies that when the main file goes first, a remaining part takes its place and the item stays; when that goes too, so does the item.</summary>
    [Fact]
    public async Task ScanAsync_MainFileRemoved_PartTakesOverUntilEveryFileIsGone()
    {
        // Arrange
        var world = new ScanWorld("/media");
        AddFillers(world);
        world.AddFile("Heat cd1.mkv");
        world.AddFile("Heat cd2.mkv");
        var service = world.CreateService();
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        var heat = world.ItemAt("Heat cd1.mkv");
        world.Files["/media"].Remove("Heat cd1.mkv");
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);

        // Act
        world.Clock.Now += TimeSpan.FromDays(8);
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        var taken = (world.Items.ContainsKey(heat.Id), world.Items[heat.Id].Path, world.Parts.Count);
        world.Files["/media"].Remove("Heat cd2.mkv");
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        world.Clock.Now += TimeSpan.FromDays(8);
        var last = await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);

        // Assert
        taken.Should().Be((true, "Heat cd2.mkv", 0));
        world.Items.Should().NotContainKey(heat.Id);
        last.Value.Removed.Should().Be(1);
    }

    private static void AddFillers(ScanWorld world)
    {
        for (var i = 0; i < 10; i++)
        {
            world.AddFile($"movie-{i}.mkv");
        }
    }

    /// <summary>Verifies that grouping folders become folder tags, and that a rescan writes nothing.</summary>
    [Fact]
    public async Task ScanAsync_GroupingFolders_StoreFolderTagsOnceAndRescanWritesNothing()
    {
        // Arrange
        var world = new ScanWorld("/media");
        world.AddFile("G_Korean/Film.mkv");
        var service = world.CreateService();

        // Act
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        var firstWrites = world.FolderTagWrites;
        await service.ScanAsync(new ScanRequest(world.Library.Id), Cancel);
        var rescanWrites = world.FolderTagWrites;
        var itemId = world.ItemAt("G_Korean/Film.mkv").Id;
        var keys = world.FolderTagKeys[itemId];

        // Assert
        firstWrites.Should().Be(1);
        rescanWrites.Should().Be(1);
        keys.Should().Equal("g_korean");
    }
}
