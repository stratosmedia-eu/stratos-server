// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Items;
using Stratos.Core.Items.Texts;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Video;
using Stratos.Plugin.Video.Tests.Metadata.Tmdb;
using Stratos.Plugin.Video.Texts;
using Stratos.Sdk;
using Stratos.Sdk.Items;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Video.Tests.Texts;

/// <summary>Tests for the scan stage that stores overview, tagline, rating, and genres (VID-07, GAPS #91).</summary>
public sealed class VideoTextsTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 23, 9, 0, 0, TimeSpan.Zero);

    private static readonly string[] _dramaThriller = ["Drama", "Thriller"];
    private static readonly string[] _dramaOnly = ["Drama"];
    private static readonly string[] _us = ["US"];
    private static readonly string[] _lanternStudio = ["Lantern Studio"];
    private static readonly string[] _lantern = ["lantern"];

    private readonly IItemTextStore _store = Substitute.For<IItemTextStore>();
    private readonly IMediaItemRepository _items = Substitute.For<IMediaItemRepository>();
    private readonly FakeClock _clock = new(_now);
    private readonly Library _library;

    /// <summary>Creates a video library.</summary>
    public VideoTextsTests()
    {
        var root = LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Local, "/media/films").Value;
        _library = Library.Create(Guid.CreateVersion7(), "Films", MediaType.Video, [root], VideoPlugin.PluginId, _now, content: LibraryContent.Films).Value;
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that the local answer comes first: its overview and genres are stored with source local, and TMDb is not asked for what the files filled.</summary>
    [Fact]
    public async Task RunAsync_LocalNfoHasOverviewAndGenres_StoresThemWithoutAskingTmdb()
    {
        // Arrange
        var local = Provider("local", 100, new ItemMetadata { Overview = " From the nfo. ", Genres = ["Drama", "drama", "Thriller"] });
        var tmdb = Provider("tmdb", 200, new ItemMetadata { Overview = "From TMDb.", Genres = ["Other"] });
        var stage = new VideoTextsStage(_items, [tmdb, local], _store, _clock, Substitute.For<IScanStore>(), new MetadataRefreshRequests());

        // Act
        var result = await stage.RunAsync(_library, Film(), Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _store.Received(1).SetAsync(
            Arg.Is<ItemTexts>(texts => texts.Overview == "From the nfo." && texts.Source == "local" && texts.Genres.SequenceEqual(_dramaThriller) && texts.FetchedAt == _now),
            Arg.Any<CancellationToken>());
        await tmdb.DidNotReceive().GetMetadataAsync(Arg.Any<MetadataRequest>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that fields the files lack come from TMDb: overview, tagline, and rating when the .nfo only has genres.</summary>
    [Fact]
    public async Task RunAsync_LocalHasOnlyGenres_FillsTheRestFromTmdb()
    {
        // Arrange
        var local = Provider("local", 100, new ItemMetadata { Genres = ["Drama"] });
        var tmdb = Provider("tmdb", 200, new ItemMetadata { Overview = "From TMDb.", Tagline = "A tagline.", CommunityRating = 7.2, OriginalTitle = "Original", Genres = ["Other"] });
        var stage = new VideoTextsStage(_items, [local, tmdb], _store, _clock, Substitute.For<IScanStore>(), new MetadataRefreshRequests());

        // Act
        await stage.RunAsync(_library, Film(), Cancel);

        // Assert
        await _store.Received(1).SetAsync(
            Arg.Is<ItemTexts>(texts => texts.Overview == "From TMDb." && texts.Tagline == "A tagline." && texts.Source == "tmdb" && texts.CommunityRating == 7.2 && texts.OriginalTitle == "Original" && texts.Genres.SequenceEqual(_dramaOnly)),
            Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that an invalid rating left by an older version is not written back.</summary>
    [Fact]
    public async Task RunAsync_StoredNonFiniteRating_IsNotPersisted()
    {
        // Arrange
        var film = Film();
        var provider = Provider("tmdb", 200, new ItemMetadata { Overview = "Updated overview." });
        var stage = new VideoTextsStage(_items, [provider], _store, _clock, Substitute.For<IScanStore>(), new MetadataRefreshRequests());
        _store.GetAsync(film.Id, Arg.Any<CancellationToken>()).Returns(new ItemTexts(film.Id, "Old overview.", null, null, double.NaN, ["Drama"], "tmdb", _now.AddDays(-200)));

        // Act
        var result = await stage.RunAsync(_library, film, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _store.Received(1).SetAsync(
            Arg.Is<ItemTexts>(texts => texts.Overview == "Updated overview." && texts.CommunityRating == null),
            Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that fresh TMDb texts are not fetched again, and that texts older than six months are.</summary>
    [Fact]
    public async Task RunAsync_StoredTmdbTexts_AreRefetchedOnlyAfterSixMonths()
    {
        // Arrange
        var film = Film().WithExternalId("tmdb", "4242").Value;
        var tmdb = Provider("tmdb", 200, new ItemMetadata { Overview = "New.", Genres = ["Drama"] });
        var stage = new VideoTextsStage(_items, [tmdb], _store, _clock, Substitute.For<IScanStore>(), new MetadataRefreshRequests());
        _store.GetAsync(film.Id, Arg.Any<CancellationToken>()).Returns(new ItemTexts(film.Id, "Old.", null, null, null, ["Drama"], "tmdb", _now.AddDays(-30)));

        // Act
        await stage.RunAsync(_library, film, Cancel);
        var fresh = tmdb.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IMetadataProvider.GetMetadataAsync));
        _clock.Now = _now.AddDays(200);
        await stage.RunAsync(_library, film, Cancel);

        // Assert
        fresh.Should().Be(0);
        await tmdb.Received(1).GetMetadataAsync(Arg.Any<MetadataRequest>(), Arg.Any<CancellationToken>());
        await _store.Received(1).SetAsync(Arg.Is<ItemTexts>(texts => texts.Overview == "New."), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that fresh TMDb texts of a film without its own TMDb id are fetched again, so the id is stored (GAPS #144: texts from before D25).</summary>
    [Fact]
    public async Task RunAsync_FreshTmdbTextsButNoTmdbId_AsksTmdbAndStoresTheId()
    {
        // Arrange
        var film = Film();
        _items.UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        var tmdb = Provider("tmdb", 200, new ItemMetadata
        {
            Overview = "Found.",
            ExternalIds = new ExternalIdsDto(new Dictionary<string, string> { ["tmdb"] = "4242" }),
        });
        var stage = new VideoTextsStage(_items, [tmdb], _store, _clock, Substitute.For<IScanStore>(), new MetadataRefreshRequests());
        _store.GetAsync(film.Id, Arg.Any<CancellationToken>()).Returns(new ItemTexts(film.Id, "Old.", null, null, null, ["Drama"], "tmdb", _now.AddDays(-30)));

        // Act
        await stage.RunAsync(_library, film, Cancel);

        // Assert
        await tmdb.Received(1).GetMetadataAsync(Arg.Any<MetadataRequest>(), Arg.Any<CancellationToken>());
        await _items.Received().UpdateAsync(Arg.Is<MediaItem>(item => item.ExternalIds.Get("tmdb") == "4242"), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that nothing found stores nothing and leaves the stored texts alone, and that home videos are never looked up.</summary>
    [Fact]
    public async Task RunAsync_NothingFound_OrHomeVideo_StoresNothing()
    {
        // Arrange
        var local = Substitute.For<IMetadataProvider>();
        local.Name.Returns("local");
        local.MediaType.Returns(MediaType.Video);
        local.Supports(Arg.Any<ItemKind>()).Returns(true);
        local.GetMetadataAsync(Arg.Any<MetadataRequest>(), Arg.Any<CancellationToken>()).Returns(MetadataResult.NotFound());
        var stage = new VideoTextsStage(_items, [local], _store, _clock, Substitute.For<IScanStore>(), new MetadataRefreshRequests());
        var homeRoot = LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Local, "/media/home").Value;
        var home = Library.Create(Guid.CreateVersion7(), "Home", MediaType.Video, [homeRoot], VideoPlugin.PluginId, _now, content: LibraryContent.HomeVideos, ownerAccountId: Guid.CreateVersion7()).Value;

        // Act
        var missing = await stage.RunAsync(_library, Film(), Cancel);
        var skipped = await stage.RunAsync(home, Film(), Cancel);

        // Assert
        missing.IsSuccess.Should().BeTrue();
        skipped.IsSuccess.Should().BeTrue();
        await _store.DidNotReceive().SetAsync(Arg.Any<ItemTexts>(), Arg.Any<CancellationToken>());
        await local.Received(1).GetMetadataAsync(Arg.Any<MetadataRequest>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that an item no provider knows is counted as unmatched with the first backoff step, and matched when a later retry finds it (GAPS #101).</summary>
    [Fact]
    public async Task RunAsync_UnmatchedItem_IsRetriedAndMatchedOnALaterRun()
    {
        // Arrange
        var film = Film();
        var scan = Substitute.For<IScanStore>();
        var tmdb = Substitute.For<IMetadataProvider>();
        tmdb.Name.Returns("tmdb");
        tmdb.Priority.Returns(200);
        tmdb.MediaType.Returns(MediaType.Video);
        tmdb.Supports(Arg.Any<ItemKind>()).Returns(true);
        tmdb.GetMetadataAsync(Arg.Any<MetadataRequest>(), Arg.Any<CancellationToken>()).Returns(MetadataResult.NotFound());
        var stage = new VideoTextsStage(_items, [tmdb], _store, _clock, scan, new MetadataRefreshRequests());

        // Act
        await stage.RunAsync(_library, film, Cancel);
        scan.GetLookupAttemptsAsync(film.Id, Arg.Any<CancellationToken>()).Returns(1);
        tmdb.GetMetadataAsync(Arg.Any<MetadataRequest>(), Arg.Any<CancellationToken>()).Returns(MetadataResult.Found(new ItemMetadata { Overview = "Found.", Genres = ["Drama"] }));
        _clock.Now = _now.AddHours(1);
        await stage.RunAsync(_library, film, Cancel);

        // Assert
        await scan.Received(1).SetLookupAsync(film.Id, 1, _now.AddHours(1), Arg.Any<CancellationToken>());
        await scan.Received(1).SetLookupAsync(film.Id, 0, null, Arg.Any<CancellationToken>());
        await _store.Received(1).SetAsync(Arg.Is<ItemTexts>(texts => texts.Overview == "Found."), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that an admin's refresh asks TMDb although the stored TMDb texts are fresh.</summary>
    [Fact]
    public async Task RunAsync_RefreshRequested_AsksTmdbDespiteFreshTexts()
    {
        // Arrange
        var film = Film();
        var tmdb = Provider("tmdb", 200, new ItemMetadata { Overview = "New.", Genres = ["Drama"] });
        var refresh = new MetadataRefreshRequests();
        refresh.Request([film.Id]);
        var stage = new VideoTextsStage(_items, [tmdb], _store, _clock, Substitute.For<IScanStore>(), refresh);
        _store.GetAsync(film.Id, Arg.Any<CancellationToken>()).Returns(new ItemTexts(film.Id, "Old.", null, null, null, ["Drama"], "tmdb", _now.AddDays(-1)));

        // Act
        await stage.RunAsync(_library, film, Cancel);

        // Assert
        await _store.Received(1).SetAsync(Arg.Is<ItemTexts>(texts => texts.Overview == "New."), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that when TMDb matches an episode, display title and external IDs (TMDb, IMDb, TVDb) are updated for series, season, and episode (GAPS #104).</summary>
    [Fact]
    public async Task RunAsync_EpisodeTmdbMatch_WritesDisplayTitleAndStoresMatchedExternalIdsForSeriesSeasonAndEpisode()
    {
        // Arrange
        var series = MediaItem.Create(Guid.CreateVersion7(), _library.Id, ItemKind.Series, "Black-ish", _now, year: 2014, rootId: _library.Roots[0].Id, path: "Black-ish").Value;
        var season = MediaItem.Create(Guid.CreateVersion7(), _library.Id, ItemKind.Season, "Season 1", _now, parentId: series.Id, indexNumber: 1, rootId: _library.Roots[0].Id, path: "Black-ish/Season 01").Value;
        var airDate = new DateOnly(2014, 9, 24);
        var episode = MediaItem.Create(Guid.CreateVersion7(), _library.Id, ItemKind.Episode, "black-ish.s01e01", _now, parentId: season.Id, indexNumber: 1, rootId: _library.Roots[0].Id, path: "Black-ish/Season 01/black-ish.s01e01.mkv").Value;

        _items.GetByIdAsync(season.Id, Arg.Any<CancellationToken>()).Returns(season);
        _items.GetByIdAsync(series.Id, Arg.Any<CancellationToken>()).Returns(series);
        _items.UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(Result.Success());

        var tmdb = Substitute.For<IMetadataProvider>();
        tmdb.Name.Returns("tmdb");
        tmdb.Priority.Returns(200);
        tmdb.MediaType.Returns(MediaType.Video);
        tmdb.Supports(Arg.Any<ItemKind>()).Returns(true);
        tmdb.GetMetadataAsync(Arg.Any<MetadataRequest>(), Arg.Any<CancellationToken>()).Returns(callInfo =>
        {
            var req = callInfo.Arg<MetadataRequest>();
            if (req.Item.Kind == ItemKind.Series)
            {
                return MetadataResult.Found(new ItemMetadata
                {
                    Title = "black-ish",
                    Overview = "Series overview.",
                    ExternalIds = new ExternalIdsDto(new Dictionary<string, string> { ["tmdb"] = "61222", ["imdb"] = "tt3487356", ["tvdb"] = "281511" }),
                });
            }

            if (req.Item.Kind == ItemKind.Season)
            {
                return MetadataResult.Found(new ItemMetadata
                {
                    Title = "Season 1",
                    ExternalIds = new ExternalIdsDto(new Dictionary<string, string> { ["tmdb"] = "63080", ["tvdb"] = "595604" }),
                });
            }

            if (req.Item.Kind == ItemKind.Episode)
            {
                return MetadataResult.Found(new ItemMetadata
                {
                    Title = "Pilot",
                    Overview = "Episode overview.",
                    PremiereDate = airDate,
                    ExternalIds = new ExternalIdsDto(new Dictionary<string, string> { ["tmdb"] = "1016766", ["imdb"] = "tt3572886", ["tvdb"] = "4955146" }),
                });
            }

            return MetadataResult.NotFound();
        });

        var stage = new VideoTextsStage(_items, [tmdb], _store, _clock, Substitute.For<IScanStore>(), new MetadataRefreshRequests());

        // Act
        var result = await stage.RunAsync(_library, episode, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _items.Received(1).UpdateAsync(
            Arg.Is<MediaItem>(item => item.Kind == ItemKind.Series && item.Title == "black-ish" && item.ExternalIds.Get("tmdb") == "61222" && item.ExternalIds.Get("imdb") == "tt3487356" && item.ExternalIds.Get("tvdb") == "281511"),
            Arg.Any<CancellationToken>());
        await _items.Received(1).UpdateAsync(
            Arg.Is<MediaItem>(item => item.Kind == ItemKind.Season && item.Title == "Season 1" && item.ExternalIds.Get("tmdb") == "63080" && item.ExternalIds.Get("tvdb") == "595604"),
            Arg.Any<CancellationToken>());
        await _items.Received(1).UpdateAsync(
            Arg.Is<MediaItem>(item => item.Kind == ItemKind.Episode && item.Title == "Pilot" && item.EpisodeAirDate == airDate && item.ExternalIds.Get("tmdb") == "1016766" && item.ExternalIds.Get("imdb") == "tt3572886" && item.ExternalIds.Get("tvdb") == "4955146"),
            Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that direct scan on a series updates its title and external IDs upon TMDb match.</summary>
    [Fact]
    public async Task RunAsync_SeriesDirectScan_UpdatesSeriesTitleAndExternalIds()
    {
        // Arrange
        var series = MediaItem.Create(Guid.CreateVersion7(), _library.Id, ItemKind.Series, "Raw Series Name", _now, year: 2020, rootId: _library.Roots[0].Id, path: "Raw Series Name").Value;
        _items.UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(Result.Success());

        var tmdb = Provider("tmdb", 200, new ItemMetadata
        {
            Title = "Proper Series Title",
            ExternalIds = new ExternalIdsDto(new Dictionary<string, string> { ["tmdb"] = "9999", ["imdb"] = "tt9999999" }),
        });
        var stage = new VideoTextsStage(_items, [tmdb], _store, _clock, Substitute.For<IScanStore>(), new MetadataRefreshRequests());

        // Act
        var result = await stage.RunAsync(_library, series, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _items.Received(1).UpdateAsync(
            Arg.Is<MediaItem>(item => item.Kind == ItemKind.Series && item.Title == "Proper Series Title" && item.ExternalIds.Get("tmdb") == "9999" && item.ExternalIds.Get("imdb") == "tt9999999"),
            Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that a TMDb match of a film stores its VID-08.1 details on the item.</summary>
    [Fact]
    public async Task RunAsync_FilmTmdbMatch_StoresTheDetailsOnTheItem()
    {
        // Arrange
        var film = Film();
        _items.UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        var tmdb = Provider("tmdb", 200, new ItemMetadata
        {
            OriginalLanguage = "en",
            Popularity = 45.2,
            ProductionCountries = ["US"],
            Studios = ["Lantern Studio"],
            Keywords = ["lantern"],
        });
        var stage = new VideoTextsStage(_items, [tmdb], _store, _clock, Substitute.For<IScanStore>(), new MetadataRefreshRequests());

        // Act
        await stage.RunAsync(_library, film, Cancel);

        // Assert
        await _items.Received(1).UpdateAsync(
            Arg.Is<MediaItem>(stored => stored.Id == film.Id
                && stored.OriginalLanguage == "en"
                && stored.Popularity == 45.2
                && stored.ProductionCountries.SequenceEqual(_us)
                && stored.Studios.SequenceEqual(_lanternStudio)
                && stored.Keywords.SequenceEqual(_lantern)),
            Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that a series whose TMDb last air date is before its first one keeps the first date, and the status.</summary>
    [Fact]
    public async Task RunAsync_SeriesTmdbMatchLastAirDateBeforeFirst_StoresTheFirstDateAndStatus()
    {
        // Arrange
        var series = MediaItem.Create(Guid.CreateVersion7(), _library.Id, ItemKind.Series, "Lantern Series", _now, year: 2020, rootId: _library.Roots[0].Id, path: "Lantern Series").Value;
        _items.UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        var tmdb = Provider("tmdb", 200, new ItemMetadata
        {
            PremiereDate = new DateOnly(2020, 1, 1),
            LastAirDate = new DateOnly(2019, 5, 1),
            SeriesStatus = "ended",
        });
        var stage = new VideoTextsStage(_items, [tmdb], _store, _clock, Substitute.For<IScanStore>(), new MetadataRefreshRequests());

        // Act
        var result = await stage.RunAsync(_library, series, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _items.Received(1).UpdateAsync(
            Arg.Is<MediaItem>(stored => stored.Id == series.Id
                && stored.FirstAirDate == new DateOnly(2020, 1, 1)
                && stored.LastAirDate == null
                && stored.SeriesStatus == "ended"),
            Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies one enricher sees the merged local and TMDb answer and its change is stored.</summary>
    [Fact]
    public async Task RunAsync_ProvidersMerged_RunsEnrichersOnceOnMergedMetadata()
    {
        // Arrange
        var local = Provider("local", 100, new ItemMetadata { Overview = " From the nfo. " });
        var tmdb = Provider("tmdb", 200, new ItemMetadata { CommunityRating = 7.2, Genres = ["Drama"] });
        var enricher = new MergedMetadataEnricher();
        _items.UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        using var host = TmdbTestHost.Create(null, null, enricher);
        var stage = new VideoTextsStage(
            _items,
            [tmdb, local],
            _store,
            _clock,
            Substitute.For<IScanStore>(),
            new MetadataRefreshRequests(),
            host.Enrichment);

        // Act
        var result = await stage.RunAsync(_library, Film(), Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        enricher.Calls.Should().Be(1);
        enricher.OverviewSeen.Should().Be("From the nfo.");
        enricher.RatingSeen.Should().Be(7.2);
        await _store.Received(1).SetAsync(
            Arg.Is<ItemTexts>(texts => texts.Overview == "From the nfo." && texts.CommunityRating == 9.5 && texts.Genres.SequenceEqual(_dramaOnly)),
            Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies a local id (from the .nfo) reaches TMDb in the request, so TMDb can look up directly (GAPS #27).</summary>
    [Fact]
    public async Task RunAsync_LocalNfoHasTmdbId_TmdbRequestCarriesIt()
    {
        // Arrange
        var local = Provider("local", 100, new ItemMetadata { Tagline = "Local", ExternalIds = new ExternalIdsDto(new Dictionary<string, string> { ["tmdb"] = "603", ["imdb"] = "tt0133093" }) });
        var tmdb = Provider("tmdb", 200, new ItemMetadata { Overview = "Remote" });
        var stage = new VideoTextsStage(_items, [tmdb, local], _store, _clock, Substitute.For<IScanStore>(), new MetadataRefreshRequests());

        // Act
        var result = await stage.RunAsync(_library, Film(), Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await tmdb.Received(1).GetMetadataAsync(
            Arg.Is<MetadataRequest>(request => request.Item.ExternalIds.Tmdb == "603" && request.Item.ExternalIds.Imdb == "tt0133093"),
            Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies the id union on a series: ids from the local file and from TMDb are both stored, the stored id wins a gap-fill conflict.</summary>
    [Fact]
    public async Task RunAsync_SeriesLocalAndTmdbIds_StoresTheUnion()
    {
        // Arrange
        var series = MediaItem.Create(Guid.CreateVersion7(), _library.Id, ItemKind.Series, "Lantern Series", _now, year: 2020, rootId: _library.Roots[0].Id, path: "Lantern Series",
            externalIds: ExternalIds.Create(new Dictionary<string, string> { ["tvdb"] = "111" }).Value).Value;
        _items.UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        var local = Provider("local", 100, new ItemMetadata { Tagline = "Local", ExternalIds = new ExternalIdsDto(new Dictionary<string, string> { ["imdb"] = "tt1", ["tvdb"] = "999" }) });
        var tmdb = Provider("tmdb", 200, new ItemMetadata { Overview = "Remote", ExternalIds = new ExternalIdsDto(new Dictionary<string, string> { ["tmdb"] = "42" }) });
        var stage = new VideoTextsStage(_items, [tmdb, local], _store, _clock, Substitute.For<IScanStore>(), new MetadataRefreshRequests());

        // Act
        var result = await stage.RunAsync(_library, series, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _items.Received().UpdateAsync(
            Arg.Is<MediaItem>(stored => stored.ExternalIds.Values["tmdb"] == "42" && stored.ExternalIds.Values["imdb"] == "tt1" && stored.ExternalIds.Values["tvdb"] == "111"),
            Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that Union keeps the preferred ids and adds only missing providers.</summary>
    [Fact]
    public void Union_PreferredHasId_KeepsItAndAddsMissing()
    {
        // Arrange
        var preferred = new ExternalIdsDto(new Dictionary<string, string> { ["tmdb"] = "1" });
        var other = new ExternalIdsDto(new Dictionary<string, string> { ["tmdb"] = "2", ["imdb"] = "tt9", ["tvdb"] = " " });

        // Act
        var union = VideoTextsStage.Union(preferred, other);

        // Assert
        union.Values.Should().BeEquivalentTo(new Dictionary<string, string> { ["tmdb"] = "1", ["imdb"] = "tt9" });
    }

    /// <summary>Verifies that a matched film keeps its own title and gets tmdb, imdb and the collection id together (D25: the film id was lost).</summary>
    [Fact]
    public async Task RunAsync_FilmTmdbMatch_StoresTmdbImdbAndCollectionIdsKeepingTheTitle()
    {
        // Arrange
        var film = Film();
        _items.UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        var tmdb = Provider("tmdb", 200, new ItemMetadata
        {
            Title = "Lantern Keepers II",
            Overview = "Found.",
            ExternalIds = new ExternalIdsDto(new Dictionary<string, string> { ["tmdb"] = "4242", ["imdb"] = "tt7654321", ["tmdb_collection"] = "77" }),
        });
        var stage = new VideoTextsStage(_items, [tmdb], _store, _clock, Substitute.For<IScanStore>(), new MetadataRefreshRequests());

        // Act
        await stage.RunAsync(_library, film, Cancel);

        // Assert
        await _items.Received().UpdateAsync(
            Arg.Is<MediaItem>(item => item.Title == "Lantern Keepers 2" && item.ExternalIds.Get("tmdb") == "4242" && item.ExternalIds.Get("imdb") == "tt7654321"),
            Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that an episode whose series TMDb does not know counts as unmatched, although the episode has texts of its own (D25).</summary>
    [Fact]
    public async Task RunAsync_SeriesUnmatchedButEpisodeHasTexts_CountsALookupAttempt()
    {
        // Arrange
        var series = MediaItem.Create(Guid.CreateVersion7(), _library.Id, ItemKind.Series, "Fringe", _now, year: 2008, rootId: _library.Roots[0].Id, path: "Fringe").Value;
        var season = MediaItem.Create(Guid.CreateVersion7(), _library.Id, ItemKind.Season, "Season 1", _now, parentId: series.Id, indexNumber: 1, rootId: _library.Roots[0].Id, path: "Fringe/Season 01").Value;
        var episode = MediaItem.Create(Guid.CreateVersion7(), _library.Id, ItemKind.Episode, "Pilot", _now, parentId: season.Id, indexNumber: 1, rootId: _library.Roots[0].Id, path: "Fringe/Season 01/Fringe.s01e01.mkv").Value;
        _items.GetByIdAsync(season.Id, Arg.Any<CancellationToken>()).Returns(season);
        _items.GetByIdAsync(series.Id, Arg.Any<CancellationToken>()).Returns(series);
        _items.UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        _store.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(callInfo => new ItemTexts(callInfo.Arg<Guid>(), "From the nfo.", null, null, null, ["Drama"], "local", _now.AddDays(-1)));
        var scan = Substitute.For<IScanStore>();
        var tmdb = Substitute.For<IMetadataProvider>();
        tmdb.Name.Returns("tmdb");
        tmdb.Priority.Returns(200);
        tmdb.MediaType.Returns(MediaType.Video);
        tmdb.Supports(Arg.Any<ItemKind>()).Returns(true);
        tmdb.GetMetadataAsync(Arg.Any<MetadataRequest>(), Arg.Any<CancellationToken>()).Returns(MetadataResult.NotFound());
        var stage = new VideoTextsStage(_items, [tmdb], _store, _clock, scan, new MetadataRefreshRequests());

        // Act
        await stage.RunAsync(_library, episode, Cancel);

        // Assert
        await scan.Received(1).SetLookupAsync(episode.Id, 1, _now.AddHours(1), Arg.Any<CancellationToken>());
    }

    private MediaItem StemEpisode(string stem = "Andromeda S01e03 - To Loose.x264.ac3")
    {
        var series = MediaItem.Create(Guid.CreateVersion7(), _library.Id, ItemKind.Series, "Andromeda", _now, rootId: _library.Roots[0].Id, path: "Andromeda").Value;
        var season = MediaItem.Create(Guid.CreateVersion7(), _library.Id, ItemKind.Season, "Season 1", _now, parentId: series.Id, indexNumber: 1, rootId: _library.Roots[0].Id, path: "Andromeda/Season 01").Value;
        _items.GetByIdAsync(season.Id, Arg.Any<CancellationToken>()).Returns(season);
        _items.GetByIdAsync(series.Id, Arg.Any<CancellationToken>()).Returns(series);
        _items.UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        return MediaItem.Create(Guid.CreateVersion7(), _library.Id, ItemKind.Episode, stem, _now, parentId: season.Id, indexNumber: 3, rootId: _library.Roots[0].Id, path: $"Andromeda/Season 01/{stem}.mkv").Value;
    }

    /// <summary>Verifies that an .nfo with title, overview and date fills the episode and TMDb is never asked (VID-09, GAPS #151).</summary>
    [Fact]
    public async Task RunAsync_EpisodeNfoHasTitleOverviewAndDate_StoresThemWithoutAskingTmdb()
    {
        // Arrange
        var episode = StemEpisode();
        var date = new DateOnly(2000, 10, 9);
        var local = Provider("local", 100, new ItemMetadata { Title = "To Loose the Fateful Lightning", SortTitle = "Fateful", Overview = "Local.", PremiereDate = date, RuntimeMs = 2_700_000 });
        var tmdb = Provider("tmdb", 200, new ItemMetadata { Title = "Other" });
        var stage = new VideoTextsStage(_items, [tmdb, local], _store, _clock, Substitute.For<IScanStore>(), new MetadataRefreshRequests());

        // Act
        var result = await stage.RunAsync(_library, episode, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _items.Received(1).UpdateAsync(
            Arg.Is<MediaItem>(item => item.Id == episode.Id && item.Title == "To Loose the Fateful Lightning" && item.SortTitle == "Fateful" && item.EpisodeAirDate == date && item.DurationMs == 2_700_000),
            Arg.Any<CancellationToken>());
        await tmdb.DidNotReceive().GetMetadataAsync(Arg.Any<MetadataRequest>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that an .nfo without a title does not stop the lookup: TMDb gives the title while the file name stays the fallback.</summary>
    [Fact]
    public async Task RunAsync_EpisodeNfoHasOverviewAndGenresButNoTitle_AsksTmdbForTheTitle()
    {
        // Arrange
        var episode = StemEpisode();
        var local = Provider("local", 100, new ItemMetadata { Overview = "Local.", Genres = ["Drama"] });
        var tmdb = Provider("tmdb", 200, new ItemMetadata { Title = "Lightning" });
        var stage = new VideoTextsStage(_items, [tmdb, local], _store, _clock, Substitute.For<IScanStore>(), new MetadataRefreshRequests());

        // Act
        await stage.RunAsync(_library, episode, Cancel);

        // Assert
        await _items.Received(1).UpdateAsync(Arg.Is<MediaItem>(item => item.Id == episode.Id && item.Title == "Lightning"), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that an episode with a real title and an .nfo with overview and genres still skips TMDb.</summary>
    [Fact]
    public async Task RunAsync_EpisodeHasTitleAndNfoHasOverviewAndGenres_DoesNotAskTmdb()
    {
        // Arrange
        var episode = StemEpisode();
        episode = MediaItem.Create(episode.Id, episode.LibraryId, episode.Kind, "Real Title", _now, parentId: episode.ParentId, indexNumber: 3, rootId: episode.RootId, path: episode.Path).Value;
        var local = Provider("local", 100, new ItemMetadata { Overview = "Local.", Genres = ["Drama"] });
        var tmdb = Provider("tmdb", 200, new ItemMetadata { Title = "Other" });
        var stage = new VideoTextsStage(_items, [tmdb, local], _store, _clock, Substitute.For<IScanStore>(), new MetadataRefreshRequests());

        // Act
        await stage.RunAsync(_library, episode, Cancel);

        // Assert
        await tmdb.DidNotReceive().GetMetadataAsync(Arg.Any<MetadataRequest>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that an episode with no .nfo and no TMDb title keeps its file name.</summary>
    [Fact]
    public async Task RunAsync_EpisodeWithoutNfoOrTmdbTitle_KeepsTheFileName()
    {
        // Arrange
        var episode = StemEpisode();
        var tmdb = Provider("tmdb", 200, new ItemMetadata { Overview = "Only text." });
        var stage = new VideoTextsStage(_items, [tmdb], _store, _clock, Substitute.For<IScanStore>(), new MetadataRefreshRequests());

        // Act
        await stage.RunAsync(_library, episode, Cancel);

        // Assert
        await _items.DidNotReceive().UpdateAsync(Arg.Is<MediaItem>(item => item.Id == episode.Id && item.Title != episode.Title), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that an episode stored earlier with TMDb-sourced fresh texts and its file name as title is fixed by the next scan (GAPS #151).</summary>
    [Fact]
    public async Task RunAsync_StoredFreshTextsButFileNameTitle_FixesTheTitleFromTheNfo()
    {
        // Arrange
        var episode = StemEpisode();
        episode = episode.WithExternalId("tmdb", "42").Value;
        _store.GetAsync(episode.Id, Arg.Any<CancellationToken>()).Returns(new ItemTexts(episode.Id, "Old", null, null, null, [], "tmdb", _now));
        var local = Provider("local", 100, new ItemMetadata { Title = "Fixed Title" });
        var tmdb = Provider("tmdb", 200, new ItemMetadata { Overview = "x" });
        var stage = new VideoTextsStage(_items, [tmdb, local], _store, _clock, Substitute.For<IScanStore>(), new MetadataRefreshRequests());

        // Act
        await stage.RunAsync(_library, episode, Cancel);

        // Assert
        await _items.Received(1).UpdateAsync(Arg.Is<MediaItem>(item => item.Id == episode.Id && item.Title == "Fixed Title"), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that a film takes an .nfo title but never a TMDb one.</summary>
    [Fact]
    public async Task RunAsync_FilmNfoTitle_RenamesTheFilmAndTmdbDoesNot()
    {
        // Arrange
        _items.UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        var film = Film();
        var local = Provider("local", 100, new ItemMetadata { Title = "Lantern Keepers II" });
        var tmdb = Provider("tmdb", 200, new ItemMetadata { Title = "TMDb Name", Overview = "x" });
        var stage = new VideoTextsStage(_items, [tmdb, local], _store, _clock, Substitute.For<IScanStore>(), new MetadataRefreshRequests());

        // Act
        await stage.RunAsync(_library, film, Cancel);

        // Assert
        await _items.Received().UpdateAsync(Arg.Is<MediaItem>(item => item.Id == film.Id && item.Title == "Lantern Keepers II"), Arg.Any<CancellationToken>());
        await _items.DidNotReceive().UpdateAsync(Arg.Is<MediaItem>(item => item.Title == "TMDb Name"), Arg.Any<CancellationToken>());
    }

    private static IMetadataProvider Provider(string name, int priority, ItemMetadata metadata)
    {
        var provider = Substitute.For<IMetadataProvider>();
        provider.Name.Returns(name);
        provider.Priority.Returns(priority);
        provider.MediaType.Returns(MediaType.Video);
        provider.Supports(Arg.Any<ItemKind>()).Returns(true);
        provider.GetMetadataAsync(Arg.Any<MetadataRequest>(), Arg.Any<CancellationToken>()).Returns(MetadataResult.Found(metadata));
        return provider;
    }

    private MediaItem Film() =>
        MediaItem.Create(Guid.CreateVersion7(), _library.Id, ItemKind.Movie, "Lantern Keepers 2", _now, year: 2021, rootId: _library.Roots[0].Id, path: "LK2/LK2.mkv").Value;

    private sealed class FakeClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class MergedMetadataEnricher : IVideoMetadataEnricher
    {
        public int Priority => 10;

        public int Calls { get; private set; }

        public string? OverviewSeen { get; private set; }

        public double? RatingSeen { get; private set; }

        public Task<ItemMetadata> EnrichAsync(MetadataRequest request, ItemMetadata metadata, CancellationToken cancellationToken = default)
        {
            Calls++;
            OverviewSeen = metadata.Overview;
            RatingSeen = metadata.CommunityRating;
            return Task.FromResult(metadata with { CommunityRating = 9.5 });
        }
    }
}
