// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using AwesomeAssertions.Execution;
using Dapper;
using Stratos.Core.Items;
using Stratos.Core.Items.Queries;
using Stratos.Core.Playback;
using Stratos.Sdk;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Playback;
using Stratos.Sdk.Progress;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IMediaItemQueries"/> must have on every database provider (DB-05).
/// Each provider's test project derives one class from it.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class MediaItemQueriesContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _added = new(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _played = new(2026, 10, 11, 20, 30, 0, TimeSpan.Zero);
    private static readonly string[] _titles = ["gamma", "Beta", "epsilon", "alpha", "Delta"];

    /// <summary>
    /// Verifies paging of a library: only top-level items of that library, ordered by title the way people read
    /// it (case does not decide), with the totals the API reports.
    /// </summary>
    [Fact]
    public async Task ListByLibraryAsync_FiveItemsPageSizeTwo_ReturnsOrderedPagesWithTotals()
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var account = await SeedAccountAsync();
        var profile = account.Profiles[0].Id;
        var library = await SeedLibraryAsync();
        var items = new List<MediaItem>();
        foreach (var title in _titles)
        {
            items.Add(await SeedItemAsync(library.Id, title: title));
        }

        await SeedItemAsync(library.Id, parentId: items[0].Id, title: "A child, not top level");
        await SeedItemAsync((await SeedLibraryAsync()).Id, title: "alpha in another library");

        // Act
        var first = await queries.ListByLibraryAsync(library.Id, profile, new PageRequest(1, 2), Cancel);
        var second = await queries.ListByLibraryAsync(library.Id, profile, new PageRequest(2, 2), Cancel);
        var third = await queries.ListByLibraryAsync(library.Id, profile, new PageRequest(3, 2), Cancel);
        var beyond = await queries.ListByLibraryAsync(library.Id, profile, new PageRequest(4, 2), Cancel);

        // Assert
        first.Items.Select(item => item.Title).Should().Equal("alpha", "Beta");
        second.Items.Select(item => item.Title).Should().Equal("Delta", "epsilon");
        third.Items.Select(item => item.Title).Should().Equal("gamma");
        beyond.Items.Should().BeEmpty();
        (first.Page, first.PageSize, first.TotalItems, first.TotalPages).Should().Be((1, 2, 5, 3));
        beyond.TotalItems.Should().Be(5);
    }

    /// <summary>Verifies that summaries by identifier come back for the items that exist, without any profile's progress, and not for unknown ones (GAPS #55).</summary>
    [Fact]
    public async Task GetSummariesAsync_KnownAndUnknownIds_ReturnsTheKnownOnesWithoutUserData()
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var library = await SeedLibraryAsync();
        var first = await SeedItemAsync(library.Id, title: "Prvi");
        var second = await SeedItemAsync(library.Id, title: "Drugi");

        // Act
        var found = await queries.GetSummariesAsync([first.Id, second.Id, Guid.CreateVersion7()], Cancel);
        var none = await queries.GetSummariesAsync([], Cancel);

        // Assert
        found.Select(item => item.Title).Should().BeEquivalentTo("Prvi", "Drugi");
        found.Should().OnlyContain(item => item.UserData == null);
        none.Should().BeEmpty();
    }

    /// <summary>
    /// Verifies the order of titles per profile language (I18N-04): a profile in Croatian gets the Croatian alphabet
    /// (c, č, ć, d, đ, s, š, z, ž), a profile in English (or with no language) the general Unicode order. The server's
    /// language counts for a profile that follows it.
    /// </summary>
    [Fact]
    public async Task ListByLibraryAsync_ProfileLanguage_DecidesTheAlphabet()
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var account = await SeedAccountAsync();
        var profile = account.Profiles[0].Id;
        var library = await SeedLibraryAsync();
        foreach (var title in new[] { "Žlica", "Čaj", "Cvijet", "Đak", "Dar", "Šal", "Sat", "Ćup", "Zub", "Cvrčak" })
        {
            await SeedItemAsync(library.Id, title: title);
        }

        string[] croatian = ["Cvijet", "Cvrčak", "Čaj", "Ćup", "Dar", "Đak", "Sat", "Šal", "Zub", "Žlica"];
        async Task<IReadOnlyList<string>> TitlesAsync() =>
            [.. (await queries.ListByLibraryAsync(library.Id, profile, new PageRequest(1, 50), Cancel)).Items.Select(item => item.Title)];

        // Act
        var neutral = await TitlesAsync();
        await SetProfileLanguageAsync(profile, "hr-HR");
        var inCroatian = await TitlesAsync();
        await SetProfileLanguageAsync(profile, "en");
        var inEnglish = await TitlesAsync();
        await SetProfileLanguageAsync(profile, null);
        await SetServerLanguageAsync("\"hr\"");
        var followsServer = await TitlesAsync();

        // Assert
        inCroatian.Should().Equal(croatian);
        followsServer.Should().Equal(croatian);
        neutral.Should().NotEqual(croatian, "the general Unicode order treats č and ć as variants of c");
        inEnglish.Should().Equal(neutral);
        neutral.Take(3).Should().Equal("Čaj", "Ćup", "Cvijet");
    }

    /// <summary>Verifies that an item on an offline root is reported unavailable, and available again once the root is back (NSRC-05).</summary>
    [Fact]
    public async Task GetDetailAsync_RootOffline_ReportsUnavailableUntilRootReturns()
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var scanStore = await GetAsync<Stratos.Core.Scanning.IScanStore>();
        var profile = (await SeedAccountAsync()).Profiles[0].Id;
        var library = await SeedLibraryAsync();
        var rootId = library.Roots[0].Id;
        var item = await SeedItemAsync(library.Id, rootId);

        // Act
        var before = await queries.GetDetailAsync(item.Id, profile, Cancel);
        await scanStore.MarkRootOfflineAsync(rootId, _added, Cancel);
        var offline = await queries.GetDetailAsync(item.Id, profile, Cancel);
        var listed = (await queries.ListByLibraryAsync(library.Id, profile, new PageRequest(1, 20), Cancel)).Items.Single();
        await scanStore.MarkRootOnlineAsync(rootId, _added.AddHours(1), Cancel);
        var after = await queries.GetDetailAsync(item.Id, profile, Cancel);

        // Assert
        before!.Unavailable.Should().BeNull();
        offline!.Unavailable.Should().BeTrue();
        listed.Unavailable.Should().BeTrue();
        after!.Unavailable.Should().BeNull();
    }

    /// <summary>Verifies that a summary carries the item's fields, the media type of its library, and its external IDs.</summary>
    [Fact]
    public async Task ListByLibraryAsync_OneItem_ReturnsItsSummary()
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var account = await SeedAccountAsync();
        var library = await SeedLibraryAsync();
        var item = TestDataFactory.CreateMediaItem(library.Id, library.Roots[0].Id, withExternalIds: true);
        await (await GetAsync<IMediaItemRepository>()).AddAsync(item, Cancel);

        // Act
        var page = await queries.ListByLibraryAsync(library.Id, account.Profiles[0].Id, new PageRequest(), Cancel);

        // Assert
        var summary = page.Items.Should().ContainSingle().Subject;
        summary.Id.Should().Be(item.Id);
        summary.LibraryId.Should().Be(library.Id);
        summary.MediaType.Should().Be(library.MediaType);
        summary.Kind.Should().Be(item.Kind);
        summary.Title.Should().Be(item.Title);
        summary.Year.Should().Be(item.Year);
        summary.DurationMs.Should().Be(item.DurationMs);
        summary.DateAdded.Should().Be(item.DateAdded);
        summary.ExternalIds.Tmdb.Should().Be("603");
        summary.ExternalIds.Imdb.Should().Be("tt0133093");
        summary.ParentId.Should().BeNull();
        summary.UserData.Should().BeNull();
    }

    /// <summary>Verifies that the summary holds the asking profile's own progress and nobody else's.</summary>
    [Fact]
    public async Task ListByLibraryAsync_ProfileWithPlaybackState_FillsOnlyItsOwnUserData()
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var account = await SeedAccountAsync(extraProfiles: 1);
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        await (await GetAsync<IPlaybackStateRepository>()).SaveAsync(PlaybackState.Create(account.Profiles[0].Id, item.Id, 1_234, false, _played).Value, Cancel);

        // Act
        var mine = await queries.ListByLibraryAsync(library.Id, account.Profiles[0].Id, new PageRequest(), Cancel);
        var theirs = await queries.ListByLibraryAsync(library.Id, account.Profiles[1].Id, new PageRequest(), Cancel);

        // Assert
        mine.Items.Single().UserData.Should().Be(new UserItemDataDto(1_234, false, _played));
        theirs.Items.Single().UserData.Should().BeNull();
    }

    /// <summary>Verifies that a library nobody stored has an empty page, and that an invalid page request is refused.</summary>
    [Fact]
    public async Task ListByLibraryAsync_UnknownLibraryAndInvalidPage_ReturnsEmptyPageAndRefuses()
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var account = await SeedAccountAsync();
        var profile = account.Profiles[0].Id;

        // Act
        var page = await queries.ListByLibraryAsync(Guid.CreateVersion7(), profile, new PageRequest(), Cancel);
        var invalid = async () => await queries.ListByLibraryAsync(Guid.CreateVersion7(), profile, new PageRequest(0, 20), Cancel);

        // Assert
        page.Items.Should().BeEmpty();
        page.TotalItems.Should().Be(0);
        await invalid.Should().ThrowAsync<ArgumentException>();
    }

    /// <summary>Verifies that a profile that does not exist sees nothing: a hidden item looks like a missing one (D-13).</summary>
    [Fact]
    public async Task Queries_UnknownProfile_SeeNothing()
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var library = await SeedLibraryAsync();
        var parent = await SeedItemAsync(library.Id);
        await SeedItemAsync(library.Id, parentId: parent.Id);
        var stranger = Guid.CreateVersion7();

        // Act
        var page = await queries.ListByLibraryAsync(library.Id, stranger, new PageRequest(), Cancel);
        var children = await queries.ListChildrenAsync(parent.Id, stranger, Cancel);
        var detail = await queries.GetDetailAsync(parent.Id, stranger, Cancel);

        // Assert
        page.Items.Should().BeEmpty();
        page.TotalItems.Should().Be(0);
        children.Should().BeEmpty();
        detail.Should().BeNull();
    }

    /// <summary>Verifies that the children of an item come back ordered by title, with the asking profile's progress.</summary>
    [Fact]
    public async Task ListChildrenAsync_SeveralChildren_ReturnsThemOrderedByTitle()
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var account = await SeedAccountAsync();
        var library = await SeedLibraryAsync();
        var parent = await SeedItemAsync(library.Id, title: "Series");
        var second = await SeedItemAsync(library.Id, parentId: parent.Id, title: "beta");
        var first = await SeedItemAsync(library.Id, parentId: parent.Id, title: "Alpha");
        await SeedItemAsync(library.Id, title: "Not a child");
        await (await GetAsync<IPlaybackStateRepository>()).SaveAsync(PlaybackState.Create(account.Profiles[0].Id, second.Id, 500, true, _played).Value, Cancel);

        // Act
        var children = await queries.ListChildrenAsync(parent.Id, account.Profiles[0].Id, Cancel);

        // Assert
        children.Select(child => child.Id).Should().Equal(first.Id, second.Id);
        children.Select(child => child.ParentId).Should().OnlyContain(id => id == parent.Id);
        children[0].UserData.Should().BeNull();
        children[1].UserData.Should().Be(new UserItemDataDto(500, true, _played));
    }

    /// <summary>Verifies that the episodes of a season come back in episode order, the unnumbered last.</summary>
    [Fact]
    public async Task ListChildrenAsync_Episodes_ReturnsThemInEpisodeOrder()
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var items = await GetAsync<IMediaItemRepository>();
        var account = await SeedAccountAsync();
        var library = await SeedLibraryAsync();
        var season = await SeedItemAsync(library.Id, title: "Season 1");
        var added = _played;
        MediaItem Episode(string title, int? number) =>
            MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Episode, title, added, season.Id, indexNumber: number).Value;
        var episodes = new[] { Episode("Alpha extra", null), Episode("Zulu", 2), Episode("Bravo", 10), Episode("Charlie", 1) };
        foreach (var episode in episodes)
        {
            (await items.AddAsync(episode, Cancel)).IsSuccess.Should().BeTrue();
        }

        // Act
        var children = await queries.ListChildrenAsync(season.Id, account.Profiles[0].Id, Cancel);

        // Assert
        children.Select(child => child.Title).Should().Equal("Charlie", "Zulu", "Bravo", "Alpha extra");
    }

    /// <summary>Verifies that the detail page holds the streams, the child count, and the certification of the profile's own country.</summary>
    [Fact]
    public async Task GetDetailAsync_ItemWithStreamsChildrenAndRatings_ReturnsEverythingTheDetailPageShows()
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var items = await GetAsync<IMediaItemRepository>();
        var account = await SeedAccountAsync(ratingCountry: "DE");
        var library = await SeedLibraryAsync();
        var item = CreateItemWithRatings(library.Id, ("US", "PG-13", 13), ("DE", "FSK 12", 12));
        await items.AddAsync(item, Cancel);
        await SeedItemAsync(library.Id, parentId: item.Id);
        await SeedItemAsync(library.Id, parentId: item.Id);
        var video = MediaStream.Create(0, MediaStreamKind.Video, "hevc", width: 3840, height: 2160, frameRate: 24, bitDepth: 10, hdr: HdrFormat.DolbyVision).Value;
        var audio = MediaStream.Create(1, MediaStreamKind.Audio, "truehd", language: "eng", channels: 8, sampleRate: 48_000).Value;
        await items.ReplaceStreamsAsync(item.Id, [audio, video], Cancel);

        // Act
        var detail = await queries.GetDetailAsync(item.Id, account.Profiles[0].Id, Cancel);

        // Assert
        detail.Should().NotBeNull();
        detail.Id.Should().Be(item.Id);
        detail.Title.Should().Be(item.Title);
        detail.MediaType.Should().Be(library.MediaType);
        detail.Certification.Should().Be("FSK 12");
        detail.MinimumAge.Should().Be(12);
        detail.ChildCount.Should().Be(2);
        detail.Streams.Select(stream => stream.Index).Should().Equal(0, 1);
        detail.Streams[0].Hdr.Should().Be(HdrFormat.DolbyVision);
        detail.Streams[0].Width.Should().Be(3840);
        detail.Streams[1].Channels.Should().Be(8);
        detail.Streams.Should().OnlyContain(stream => !stream.IsExternal);
    }

    /// <summary>
    /// Verifies which certification the detail page shows: the profile's own country first, then US, and with
    /// neither the first country in code order.
    /// </summary>
    /// <param name="accountCountry">The rating country of the asking profile's account, if it has one.</param>
    /// <param name="expectedCertification">The certification the page must show.</param>
    [Theory]
    [InlineData("DE", "FSK 12")]
    [InlineData("GB", "15")]
    [InlineData("FR", "PG-13")]
    [InlineData(null, "PG-13")]
    public async Task GetDetailAsync_ItemWithSeveralRatings_ShowsTheCertificationOfTheBestCountry(string? accountCountry, string expectedCertification)
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var account = await SeedAccountAsync(ratingCountry: accountCountry);
        var library = await SeedLibraryAsync();
        var item = CreateItemWithRatings(library.Id, ("GB", "15", 15), ("US", "PG-13", 13), ("DE", "FSK 12", 12));
        await (await GetAsync<IMediaItemRepository>()).AddAsync(item, Cancel);
        await SetServerCountryAsync(null);

        // Act
        var detail = await queries.GetDetailAsync(item.Id, account.Profiles[0].Id, Cancel);

        // Assert
        detail!.Certification.Should().Be(expectedCertification);
    }

    /// <summary>Verifies the server default and Croatia-to-Germany fallback in the rating-country order.</summary>
    /// <param name="accountCountry">The account's configured rating country.</param>
    /// <param name="serverCountry">The server's default rating country, if set.</param>
    /// <param name="expectedCertification">The certification selected for the item.</param>
    [Theory]
    [InlineData("FR", "DE", "FSK 12")]
    [InlineData("HR", "US", "FSK 12")]
    [InlineData(null, null, "PG-13")]
    public async Task GetDetailAsync_ServerDefaultAndRegionalFallback_SelectExpectedCertification(string? accountCountry, string? serverCountry, string expectedCertification)
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var account = await SeedAccountAsync(ratingCountry: accountCountry);
        var library = await SeedLibraryAsync();
        var item = CreateItemWithRatings(library.Id, ("US", "PG-13", 13), ("DE", "FSK 12", 12));
        await (await GetAsync<IMediaItemRepository>()).AddAsync(item, Cancel);
        await SetServerCountryAsync(serverCountry);

        // Act
        var detail = await queries.GetDetailAsync(item.Id, account.Profiles[0].Id, Cancel);

        // Assert
        detail!.Certification.Should().Be(expectedCertification);
    }

    /// <summary>Verifies that with neither the profile's country nor US among the ratings, the first country in code order is shown.</summary>
    [Fact]
    public async Task GetDetailAsync_NoRatingForProfileCountryOrUs_ShowsTheFirstCountry()
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var account = await SeedAccountAsync();
        var library = await SeedLibraryAsync();
        var item = CreateItemWithRatings(library.Id, ("GB", "15", 15), ("DE", "FSK 12", 12));
        await (await GetAsync<IMediaItemRepository>()).AddAsync(item, Cancel);
        await SetServerCountryAsync(null);

        // Act
        var detail = await queries.GetDetailAsync(item.Id, account.Profiles[0].Id, Cancel);

        // Assert
        detail!.Certification.Should().Be("FSK 12");
    }

    /// <summary>Verifies that an item without ratings, streams, or children has an empty but complete detail page.</summary>
    [Fact]
    public async Task GetDetailAsync_BareItem_ReturnsDetailWithoutCertificationStreamsOrChildren()
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var account = await SeedAccountAsync();
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);

        // Act
        var detail = await queries.GetDetailAsync(item.Id, account.Profiles[0].Id, Cancel);

        // Assert
        detail.Should().NotBeNull();
        detail.Certification.Should().BeNull();
        detail.MinimumAge.Should().BeNull();
        detail.ChildCount.Should().Be(0);
        detail.Streams.Should().BeEmpty();
        detail.Versions.Should().BeNull();
    }

    /// <summary>Verifies that the detail page lists the audio and subtitle tracks of the file in short form, per version (CAPI-18).</summary>
    [Fact]
    public async Task GetDetailAsync_FilmWithTwoAudioTracksAndASubtitle_ListsTheTracksPerVersion()
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var items = await GetAsync<IMediaItemRepository>();
        var account = await SeedAccountAsync();
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        var video = MediaStream.Create(0, MediaStreamKind.Video, "hevc", width: 1920, height: 1080).Value;
        var german = MediaStream.Create(1, MediaStreamKind.Audio, "eac3", language: "ger", channels: 6, isDefault: true).Value;
        var english = MediaStream.Create(2, MediaStreamKind.Audio, "aac", language: "eng", channels: 2, title: "Commentary").Value;
        var subtitle = MediaStream.Create(3, MediaStreamKind.Subtitle, "subrip", language: "eng", isForced: true).Value;
        await items.ReplaceStreamsAsync(item.Id, [video, german, english, subtitle], Cancel);

        // Act
        var detail = await queries.GetDetailAsync(item.Id, account.Profiles[0].Id, Cancel);

        // Assert
        detail.Should().NotBeNull();
        var version = detail.Versions.Should().ContainSingle().Which;
        version.AudioTracks.Select(track => (track.Index, track.Codec, track.Channels, track.IsDefault)).Should()
            .Equal((1, "eac3", 6, true), (2, "aac", 2, false));
        version.AudioTracks[1].Title.Should().Be("Commentary");
        version.AudioTracks.Should().OnlyContain(track => !string.IsNullOrEmpty(track.Language));
        var track = version.SubtitleTracks.Should().ContainSingle().Which;
        (track.Index, track.Codec, track.IsForced, track.IsExternal).Should().Be((3, "subrip", true, false));
    }

    /// <summary>Verifies that an item nobody stored has no detail page.</summary>
    [Fact]
    public async Task GetDetailAsync_UnknownItem_ReturnsNull()
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var account = await SeedAccountAsync();

        // Act
        var detail = await queries.GetDetailAsync(Guid.CreateVersion7(), account.Profiles[0].Id, Cancel);

        // Assert
        detail.Should().BeNull();
    }

    private static MediaItem CreateItemWithRatings(Guid libraryId, params (string Country, string Certification, int MinimumAge)[] ratings) =>
        MediaItem.Create(
            Guid.CreateVersion7(),
            libraryId,
            ItemKind.Movie,
            "Heat",
            _added,
            ratings: ratings.Select(rating => ContentRating.Create(rating.Country, rating.Certification, rating.MinimumAge).Value)).Value;

    private async Task SetProfileLanguageAsync(Guid profileId, string? language)
    {
        await using var connection = await OpenConnectionAsync();
        await connection.ExecuteAsync("UPDATE profiles SET language = @Language WHERE id = @ProfileId", new { Language = language, ProfileId = profileId });
    }

    private async Task SetServerLanguageAsync(string json)
    {
        await using var connection = await OpenConnectionAsync();
        await connection.ExecuteAsync("DELETE FROM server_settings WHERE key = 'server.language'");
        await connection.ExecuteAsync("INSERT INTO server_settings (key, value, updated_at) VALUES ('server.language', CAST(@Json AS " + (connection.GetType().Name.Contains("Npgsql", StringComparison.Ordinal) ? "jsonb" : "TEXT") + "), @Now)", new { Json = json, Now = _added });
    }

    private async Task SetServerCountryAsync(string? country)
    {
        var settings = await GetAsync<Stratos.Core.Server.IServerSettingStore>();
        await settings.SetAsync(new Stratos.Core.Server.ServerSetting("ratings.country", System.Text.Json.JsonSerializer.Serialize(country)), _added, Cancel);
    }

    /// <summary>Verifies that the detail of an item carries the VID-08.1 details and the VID-08.4 stream details, as stored.</summary>
    [Fact]
    public async Task GetDetailAsync_ItemWithDetailsAndStreamDetails_ReturnsThemAll()
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var repository = await GetAsync<IMediaItemRepository>();
        var profile = (await SeedAccountAsync()).Profiles[0].Id;
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id, library.Roots[0].Id);
        await repository.UpdateAsync(item.WithDetails(TestDataFactory.CreateMediaItemDetails()), Cancel);
        var video = MediaStream.Create(
            0, MediaStreamKind.Video, "hevc", width: 3840, height: 2160, bitDepth: 10, hdr: HdrFormat.Hdr10,
            colorPrimaries: "bt2020", colorTransfer: "smpte2084", colorMatrix: "bt2020nc", colorRange: "limited",
            chromaSubsampling: "4:2:0", codecTag: "hvc1", referenceFrames: 4).Value;
        await repository.ReplaceStreamsAsync(item.Id, [video], Cancel);

        // Act
        var detail = await queries.GetDetailAsync(item.Id, profile, Cancel);

        // Assert
        detail.Should().NotBeNull();
        using var scope = new AssertionScope();
        detail!.ReleaseDate.Should().Be(new DateOnly(1999, 3, 31));
        detail.FirstAirDate.Should().Be(new DateOnly(2008, 1, 20));
        detail.LastAirDate.Should().Be(new DateOnly(2013, 9, 29));
        detail.SeriesStatus.Should().Be("ended");
        detail.OriginalLanguage.Should().Be("en");
        detail.Edition.Should().Be("Director's Cut");
        detail.Popularity.Should().Be(41.5);
        detail.VoteCount.Should().Be(9000);
        detail.ProductionCountries.Should().Equal("DE", "US");
        detail.Studios.Should().Equal("Warner Bros.", "Village Roadshow");
        detail.Networks.Should().Equal("AMC");
        detail.Keywords.Should().Equal("simulation", "virtual reality");
        var stream = detail.Streams.Should().ContainSingle().Which;
        (stream.ColorPrimaries, stream.ColorTransfer, stream.ColorMatrix, stream.ColorRange, stream.ChromaSubsampling, stream.CodecTag, stream.ReferenceFrames)
            .Should().Be(("bt2020", "smpte2084", "bt2020nc", "limited", "4:2:0", "hvc1", 4));
    }
}
