// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Accounts;
using Stratos.Core.Items.Texts;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Playback;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Plugin.Music.Data;
using Stratos.Plugin.Music.Model;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Music;
using Stratos.Sdk.Playback;
using Stratos.Sdk;
using System.Net.Sockets;
using System.Net;
using System.Text.Json;
using System.Text;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>
/// Browsing through the Jellyfin-compatible port (JFC-03a), with the real host: the answers have the shapes the TV
/// clients read (JFC-R4), the three crash findings are covered, and a profile without access to a library sees none of it (D-13).
/// </summary>
public sealed class CompatBrowseTests
{
    private const string Header = "MediaBrowser Client=\"Jellyfin Android TV\", Device=\"Google TV\", DeviceId=\"tv-1\", Version=\"0.19.0\"";
    private const string GuestEmail = "guest@example.test";
    private const string GuestPassword = "Plava-Kruska-2026!";
    private static readonly DateTimeOffset _added = new(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies the library views: one per video library, each with a display preferences id (Android TV crashes without), a collection type, and the QueryResult fields.</summary>
    [Fact]
    public async Task UserViews_TwoLibraries_ReturnsViewsAndTheFieldsAppsRead()
    {
        // Arrange
        await using var host = await CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        // Act
        var views = await host.GetJsonAsync("/UserViews", token);

        // Assert
        views.GetProperty("TotalRecordCount").GetInt32().Should().Be(2);
        views.GetProperty("StartIndex").GetInt32().Should().Be(0);
        var items = views.GetProperty("Items").EnumerateArray().ToArray();
        items.Select(view => view.GetProperty("Name").GetString()).Should().Equal("Filmovi", "Serije");
        items.Select(view => view.GetProperty("CollectionType").GetString()).Should().Equal("movies", "tvshows");
        foreach (var view in items)
        {
            var id = view.GetProperty("Id").GetString();
            id.Should().MatchRegex("^[0-9a-f]{32}$");
            view.GetProperty("DisplayPreferencesId").GetString().Should().Be(id);
            view.GetProperty("Type").GetString().Should().Be("CollectionFolder");
            view.GetProperty("IsFolder").GetBoolean().Should().BeTrue();
            view.GetProperty("ServerId").GetString().Should().MatchRegex("^[0-9a-f]{32}$");
            view.GetProperty("ImageTags").EnumerateObject().Should().BeEmpty();
            view.GetProperty("UserData").GetProperty("Key").GetString().Should().NotBeNullOrEmpty();
        }

        items[0].GetProperty("Id").GetString().Should().Be(host.Films.Id.ToString("N"));
    }

    /// <summary>Verifies a library grid as Jellyfin web and Android TV ask for it: filter, recursion, sort, paging, and the fields of a movie.</summary>
    [Fact]
    public async Task Items_MoviesOfALibrarySortedAndPaged_ReturnsTheSliceTheTotalAndMovieFields()
    {
        // Arrange
        await using var host = await CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var url = $"?ParentId={host.Films.Id:N}&IncludeItemTypes=Movie&Recursive=true&SortBy=SortName&SortOrder=Ascending&StartIndex=1&Limit=1&Fields=PrimaryImageAspectRatio,MediaSourceCount";

        // Act
        var viaItems = await host.GetJsonAsync("/Items" + url, token);
        var viaUser = await host.GetJsonAsync($"/Users/{host.AdminProfileId:N}/Items" + url, token);
        var first = await host.GetJsonAsync($"/Items?ParentId={host.Films.Id:N}&IncludeItemTypes=Movie&Recursive=true&SortBy=SortName&Limit=5", token);

        // Assert
        viaUser.GetRawText().Should().Be(viaItems.GetRawText());
        (viaItems.GetProperty("TotalRecordCount").GetInt32(), viaItems.GetProperty("StartIndex").GetInt32()).Should().Be((2, 1));
        var movie = viaItems.GetProperty("Items").EnumerateArray().Single();
        movie.GetProperty("Name").GetString().Should().Be("Heat");
        first.GetProperty("Items").EnumerateArray().Select(item => item.GetProperty("Name").GetString()).Should().Equal("Arrival", "Heat");
        movie.GetProperty("Type").GetString().Should().Be("Movie");
        movie.GetProperty("MediaType").GetString().Should().Be("Video");
        movie.GetProperty("IsFolder").GetBoolean().Should().BeFalse();
        movie.GetProperty("RunTimeTicks").GetInt64().Should().Be(HeatDurationMs * 10_000);
        movie.GetProperty("ProductionYear").GetInt32().Should().Be(1995);
        movie.GetProperty("ParentId").GetString().Should().Be(host.Films.Id.ToString("N"));
        movie.GetProperty("ProviderIds").GetProperty("Tmdb").GetString().Should().Be("949");
        movie.GetProperty("ImageBlurHashes").EnumerateObject().Should().BeEmpty();
        movie.GetProperty("BackdropImageTags").GetArrayLength().Should().Be(0);
        movie.TryGetProperty("Path", out _).Should().BeFalse("the server's file path is never sent");
        var data = movie.GetProperty("UserData");
        data.GetProperty("Key").GetString().Should().NotBeNullOrEmpty();
        data.GetProperty("ItemId").GetString().Should().Be(movie.GetProperty("Id").GetString());
        (data.GetProperty("PlaybackPositionTicks").GetInt64(), data.GetProperty("Played").GetBoolean(), data.GetProperty("IsFavorite").GetBoolean()).Should().Be((0, false, false));
    }

    /// <summary>Verifies a 300-item page preserves its content when the caller skips the total and requests original titles.</summary>
    [Fact]
    public async Task Items_CountDisabledAndOriginalTitle_ReturnsTheSameLargePage()
    {
        // Arrange
        await using var host = await CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        await using var scope = host.Running.App.Services.CreateAsyncScope();
        var items = scope.ServiceProvider.GetRequiredService<IMediaItemRepository>();
        var texts = scope.ServiceProvider.GetRequiredService<IItemTextStore>();
        await texts.SetAsync(new ItemTexts(host.Arrival.Id, null, null, "Story of Your Life", null, [], "test", _added), Cancel);
        for (var index = 0; index < 299; index++)
        {
            var item = MediaItem.Create(Guid.CreateVersion7(), host.Films.Id, ItemKind.Movie, $"Walk {index:D3}", _added).Value;
            (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        }

        var route = $"/Items?ParentId={host.Films.Id:N}&IncludeItemTypes=Movie&Recursive=true";

        // Act
        var counted = await host.GetJsonAsync(route + "&Limit=300&Fields=OriginalTitle", token);
        var uncounted = await host.GetJsonAsync(route + "&Limit=300&Fields=OriginalTitle&EnableTotalRecordCount=false", token);
        var withoutField = await host.GetJsonAsync(route + "&Limit=1&Fields=Overview", token);

        // Assert
        counted.GetProperty("TotalRecordCount").GetInt32().Should().Be(301);
        uncounted.GetProperty("TotalRecordCount").GetInt32().Should().Be(0);
        uncounted.GetProperty("Items").GetArrayLength().Should().Be(300);
        uncounted.GetProperty("Items").GetRawText().Should().Be(counted.GetProperty("Items").GetRawText());
        uncounted.GetProperty("Items")[0].GetProperty("OriginalTitle").GetString().Should().Be("Story of Your Life");
        withoutField.GetProperty("Items")[0].TryGetProperty("OriginalTitle", out _).Should().BeFalse();
    }

    /// <summary>Verifies the three Jellyfin A–Z filters and the user-scoped alias use the same visible results.</summary>
    [Fact]
    public async Task Items_NameBounds_UseFoldedSortTitlesBeforePaging()
    {
        await using var host = await CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        await using var scope = host.Running.App.Services.CreateAsyncScope();
        var items = scope.ServiceProvider.GetRequiredService<IMediaItemRepository>();
        foreach (var title in new[] { "Élite", "12 Monkeys" })
        {
            var item = MediaItem.Create(Guid.CreateVersion7(), host.Films.Id, ItemKind.Movie, title, _added).Value;
            (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        }

        var url = $"?ParentId={host.Films.Id:N}&IncludeItemTypes=Movie&NameStartsWith=e&Limit=1";
        var exact = await host.GetJsonAsync("/Items" + url, token);
        var alias = await host.GetJsonAsync($"/Users/{host.AdminProfileId:N}/Items" + url, token);
        alias.GetRawText().Should().Be(exact.GetRawText());
        exact.GetProperty("TotalRecordCount").GetInt32().Should().Be(1);
        exact.GetProperty("Items").EnumerateArray().Single().GetProperty("Name").GetString().Should().Be("Élite");

        var library = $"/Items?ParentId={host.Films.Id:N}&IncludeItemTypes=Movie";
        var nonLetters = await host.GetJsonAsync(library + "&NameLessThan=A", token);
        nonLetters.GetProperty("Items").EnumerateArray().Single().GetProperty("Name").GetString().Should().Be("12 Monkeys");
        var inclusive = await host.GetJsonAsync(library + "&NameStartsWithOrGreater=%C3%89lite", token);
        inclusive.GetProperty("Items").EnumerateArray().Select(item => item.GetProperty("Name").GetString()).Should().BeEquivalentTo("Élite", "Heat");

        await host.CreateGuestAsync();
        var guest = await host.TokenAsync(GuestEmail, GuestPassword);
        (await host.GetJsonAsync("/Items" + url, guest)).GetProperty("TotalRecordCount").GetInt32().Should().Be(0);
    }

    /// <summary>Verifies that the date and production year sort keys use their respective native orders.</summary>
    [Fact]
    public async Task Items_PremiereAndProductionYearSort_UseDifferentMetadata()
    {
        // Arrange
        await using var host = await CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        await using var scope = host.Running.App.Services.CreateAsyncScope();
        var items = scope.ServiceProvider.GetRequiredService<IMediaItemRepository>();
        var details = MediaItemDetails.Create(releaseDate: new DateOnly(2020, 1, 3)).Value;
        var encore = MediaItem.Create(Guid.CreateVersion7(), host.Films.Id, ItemKind.Movie, "Encore", _added,
            year: 1990, rootId: host.Films.Roots[0].Id, path: "Encore/Encore.mkv", details: details).Value;
        (await items.AddAsync(encore, Cancel)).IsSuccess.Should().BeTrue();
        var url = $"/Items?ParentId={host.Films.Id:N}&IncludeItemTypes=Movie&Recursive=true&SortBy=";

        // Act
        var byDate = await host.GetJsonAsync(url + "PremiereDate", token);
        var byYear = await host.GetJsonAsync(url + "ProductionYear", token);

        // Assert
        byDate.GetProperty("Items").EnumerateArray().Select(item => item.GetProperty("Name").GetString()).Should().Equal("Heat", "Arrival", "Encore");
        byYear.GetProperty("Items").EnumerateArray().Select(item => item.GetProperty("Name").GetString()).Should().Equal("Encore", "Heat", "Arrival");
    }

    /// <summary>Verifies that duplicate completion reports count once and the resulting count controls item order.</summary>
    [Fact]
    public async Task Items_PlayCountSort_UsesCompletedPlaybackForTheProfile()
    {
        // Arrange
        await using var host = await CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        const long ticksPerMillisecond = 10_000;
        var end = host.Heat.DurationMs!.Value * ticksPerMillisecond;

        async Task ReportAsync(string phase, long position)
        {
            var body = JsonSerializer.Serialize(new { ItemId = host.Heat.Id, PositionTicks = position, IsPaused = true });
            using var response = await host.SendAsync(HttpMethod.Post, $"/Sessions/Playing/{phase}", token, body);
            response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        // Act
        await ReportAsync("Stopped", end);
        await ReportAsync("Stopped", end);
        await ReportAsync("Progress", 600_000 * ticksPerMillisecond);
        await ReportAsync("Stopped", end);
        var url = $"/Items?ParentId={host.Films.Id:N}&IncludeItemTypes=Movie&Recursive=true&SortBy=PlayCount";
        var descending = await host.GetJsonAsync(url + "&SortOrder=Descending", token);
        var ascending = await host.GetJsonAsync(url + "&SortOrder=Ascending", token);

        // Assert
        descending.GetProperty("Items").EnumerateArray().Select(ItemPlayCount).Should().Equal(("Heat", 2), ("Arrival", 0));
        ascending.GetProperty("Items").EnumerateArray().Select(ItemPlayCount).Should().Equal(("Arrival", 0), ("Heat", 2));

        static (string? Title, int Count) ItemPlayCount(JsonElement item) =>
            (item.GetProperty("Name").GetString(), item.GetProperty("UserData").GetProperty("PlayCount").GetInt32());
    }

    /// <summary>
    /// Verifies the movie detail page: a source with the stream list (Findroid takes <c>MediaSources.first()</c>), the container, a
    /// path-less source, and a source also for a movie without probed streams.
    /// </summary>
    [Fact]
    public async Task Item_Movie_HasAtLeastOneMediaSourceWithoutPath()
    {
        // Arrange
        await using var host = await CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        // Act
        var movie = await host.GetJsonAsync($"/Users/{host.AdminProfileId:N}/Items/{host.Heat.Id:N}", token);
        var bare = await host.GetJsonAsync($"/Items/{host.Arrival.Id:N}", token);

        // Assert
        var source = movie.GetProperty("MediaSources").EnumerateArray().Single();
        source.GetProperty("Id").GetString().Should().Be(host.Heat.Id.ToString("N"));
        source.GetProperty("Protocol").GetString().Should().Be("File");
        source.GetProperty("Container").GetString().Should().Be("mkv");
        source.GetProperty("RunTimeTicks").GetInt64().Should().Be(HeatDurationMs * 10_000);
        source.TryGetProperty("Path", out _).Should().BeFalse();
        var streams = source.GetProperty("MediaStreams").EnumerateArray().ToArray();
        streams.Select(stream => stream.GetProperty("Type").GetString()).Should().Equal("Video", "Audio");
        streams[0].GetProperty("Codec").GetString().Should().Be("h264");
        (streams[0].GetProperty("Width").GetInt32(), streams[0].GetProperty("Height").GetInt32()).Should().Be((1920, 1080));
        streams[1].GetProperty("Channels").GetInt32().Should().Be(6);
        movie.GetProperty("MediaStreams").GetArrayLength().Should().Be(2);
        movie.GetProperty("MediaSourceCount").GetInt32().Should().Be(1);
        movie.GetProperty("Genres").GetArrayLength().Should().Be(0);
        movie.GetProperty("OfficialRating").GetString().Should().Be("R");
        bare.GetProperty("MediaSources").GetArrayLength().Should().Be(1);
        bare.GetProperty("MediaSources")[0].GetProperty("MediaStreams").GetArrayLength().Should().Be(0);
    }

    /// <summary>Verifies a library view asked for like an item, and an unknown id answering 404.</summary>
    [Fact]
    public async Task Item_LibraryIdOrUnknownId_ReturnsTheViewOrNotFound()
    {
        // Arrange
        await using var host = await CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        // Act
        var view = await host.GetJsonAsync($"/Items/{host.Series.Id:N}", token);
        using var missing = await host.GetAsync($"/Items/{Guid.CreateVersion7():N}", token);

        // Assert
        (view.GetProperty("Type").GetString(), view.GetProperty("CollectionType").GetString()).Should().Be(("CollectionFolder", "tvshows"));
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies the seasons and episodes of a series: numbers, parents (Findroid reads SeriesId and SeasonId without a null check), counts, order, and the SeasonId and Season filters.</summary>
    [Fact]
    public async Task Shows_SeriesWithTwoSeasons_ReturnsSeasonsAndEpisodes()
    {
        // Arrange
        await using var host = await CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var seriesId = host.Show.Id.ToString("N");

        // Act
        var seasons = await host.GetJsonAsync($"/Shows/{seriesId}/Seasons?userId={host.AdminProfileId:N}&Fields=ItemCounts", token);
        var all = await host.GetJsonAsync($"/Shows/{seriesId}/Episodes?userId={host.AdminProfileId:N}", token);
        var seasonTwo = await host.GetJsonAsync($"/Shows/{seriesId}/Episodes?SeasonId={host.Season2.Id:N}", token);
        var byNumber = await host.GetJsonAsync($"/Shows/{seriesId}/Episodes?Season=1", token);
        var episode = await host.GetJsonAsync($"/Items/{host.EpisodeS1E2.Id:N}", token);

        // Assert
        var seasonItems = seasons.GetProperty("Items").EnumerateArray().ToArray();
        seasons.GetProperty("TotalRecordCount").GetInt32().Should().Be(2);
        seasonItems.Select(season => season.GetProperty("IndexNumber").GetInt32()).Should().Equal(1, 2);
        seasonItems.Select(season => season.GetProperty("ChildCount").GetInt32()).Should().Equal(2, 1);
        seasonItems.Should().OnlyContain(season => season.GetProperty("SeriesId").GetString() == seriesId && season.GetProperty("SeriesName").GetString() == "Svemirska patrola");
        seasonItems.Should().OnlyContain(season => season.GetProperty("Type").GetString() == "Season" && season.GetProperty("DisplayPreferencesId").GetString() == season.GetProperty("Id").GetString());
        seasonItems[0].GetProperty("UserData").GetProperty("UnplayedItemCount").GetInt32().Should().Be(1, "one of the two episodes was played");

        var episodes = all.GetProperty("Items").EnumerateArray().ToArray();
        episodes.Select(item => item.GetProperty("Name").GetString()).Should().Equal("Prva", "Druga", "Treća");
        episodes.Select(item => (item.GetProperty("ParentIndexNumber").GetInt32(), item.GetProperty("IndexNumber").GetInt32())).Should().Equal((1, 1), (1, 2), (2, 1));
        episodes.Should().OnlyContain(item => item.GetProperty("SeriesId").GetString() == seriesId && item.GetProperty("SeasonId").GetString() != null && item.GetProperty("Type").GetString() == "Episode");
        episodes[0].GetProperty("UserData").GetProperty("Played").GetBoolean().Should().BeTrue();
        seasonTwo.GetProperty("Items").EnumerateArray().Select(item => item.GetProperty("Name").GetString()).Should().Equal("Treća");
        byNumber.GetProperty("TotalRecordCount").GetInt32().Should().Be(2);
        episode.GetProperty("SeasonId").GetString().Should().Be(host.Season1.Id.ToString("N"));
        episode.GetProperty("SeasonName").GetString().Should().Be("Season 1");
        episode.GetProperty("SeriesName").GetString().Should().Be("Svemirska patrola");
        episode.GetProperty("MediaSources").GetArrayLength().Should().Be(1);
    }

    /// <summary>Verifies that the latest items are a bare JSON array (not a QueryResult), newest first, for a library and for the whole server.</summary>
    [Fact]
    public async Task ItemsLatest_Library_ReturnsABareArrayNewestFirst()
    {
        // Arrange
        await using var host = await CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        // Act
        var films = await host.GetJsonAsync($"/Items/Latest?ParentId={host.Films.Id:N}&Limit=16&GroupItems=true", token);
        var viaUser = await host.GetJsonAsync($"/Users/{host.AdminProfileId:N}/Items/Latest?ParentId={host.Films.Id:N}&Limit=16", token);
        var everything = await host.GetJsonAsync("/Items/Latest", token);
        var one = await host.GetJsonAsync($"/Items/Latest?ParentId={host.Films.Id:N}&Limit=1", token);

        // Assert
        films.ValueKind.Should().Be(JsonValueKind.Array);
        films.EnumerateArray().Select(item => item.GetProperty("Name").GetString()).Should().Equal("Heat", "Arrival");
        viaUser.GetRawText().Should().Be(films.GetRawText());
        everything.EnumerateArray().Select(item => item.GetProperty("Type").GetString()).Should().BeEquivalentTo(["Movie", "Movie", "Series"]);
        one.GetArrayLength().Should().Be(1);
    }

    /// <summary>Verifies a search by title and a filter for favorites (none marked).</summary>
    [Fact]
    public async Task Items_SearchTermAndFavorites_FilterTheList()
    {
        // Arrange
        await using var host = await CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        // Act
        var search = await host.GetJsonAsync("/Items?SearchTerm=ARRI&Recursive=true&Limit=25", token);
        var favorites = await host.GetJsonAsync("/Items?Recursive=true&Filters=IsFavorite", token);
        var unknownType = await host.GetJsonAsync("/Items?Recursive=true&IncludeItemTypes=MusicAlbum", token);

        // Assert
        search.GetProperty("Items").EnumerateArray().Select(item => item.GetProperty("Name").GetString()).Should().Equal("Arrival");
        favorites.GetProperty("TotalRecordCount").GetInt32().Should().Be(0);
        unknownType.GetProperty("Items").GetArrayLength().Should().Be(0);
    }

    /// <summary>
    /// Verifies the compat filters mapped onto the native ones (CAPI-12): Genres (pipe separated, any case), GenreIds, Years,
    /// Filters=IsPlayed|IsUnplayed|IsResumable, the genre list with ids a client can send back, and /Items/Filters and /Items/Filters2.
    /// </summary>
    [Fact]
    public async Task Items_GenreYearAndPlayedFilters_NarrowTheListAndFilterRoutesAnswer()
    {
        // Arrange
        await using var host = await CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        await using (var scope = host.Running.App.Services.CreateAsyncScope())
        {
            var texts = scope.ServiceProvider.GetRequiredService<IItemTextStore>();
            await texts.SetAsync(new ItemTexts(host.Heat.Id, null, null, null, null, ["Crime", "Drama"], "t", DateTimeOffset.UnixEpoch), Cancel);
            await texts.SetAsync(new ItemTexts(host.Arrival.Id, null, null, null, null, ["Sci-Fi", "Drama"], "t", DateTimeOffset.UnixEpoch), Cancel);
        }

        static string[] Names(JsonElement page) => [.. page.GetProperty("Items").EnumerateArray().Select(item => item.GetProperty("Name").GetString()!)];

        // Act
        var crimeOrScifi = await host.GetJsonAsync("/Items?Recursive=true&IncludeItemTypes=Movie&Genres=crime%7CSCI-FI&SortBy=SortName", token);
        var drama = await host.GetJsonAsync("/Items?Recursive=true&IncludeItemTypes=Movie&Genres=Drama&SortBy=SortName", token);
        var years = await host.GetJsonAsync("/Items?Recursive=true&IncludeItemTypes=Movie&Years=1995,1900", token);
        var genres = await host.GetJsonAsync($"/Genres?ParentId={host.Films.Id:N}", token);
        var crimeId = genres.GetProperty("Items").EnumerateArray().Single(item => item.GetProperty("Name").GetString() == "Crime").GetProperty("Id").GetString();
        var byId = await host.GetJsonAsync($"/Items?Recursive=true&IncludeItemTypes=Movie&GenreIds={crimeId}", token);
        var unknownId = await host.GetJsonAsync("/Items?Recursive=true&IncludeItemTypes=Movie&GenreIds=11111111111111111111111111111111", token);
        var unplayed = await host.GetJsonAsync("/Items?Recursive=true&IncludeItemTypes=Episode&Filters=IsUnplayed&SortBy=SortName", token);
        var played = await host.GetJsonAsync("/Items?Recursive=true&IncludeItemTypes=Episode&Filters=IsPlayed", token);
        var resumable = await host.GetJsonAsync("/Items?Recursive=true&Filters=IsResumable", token);
        var legacy = await host.GetJsonAsync($"/Items/Filters?ParentId={host.Films.Id:N}", token);
        var filters2 = await host.GetJsonAsync($"/Items/Filters2?ParentId={host.Films.Id:N}", token);

        // Assert
        Names(crimeOrScifi).Should().Equal("Arrival", "Heat");
        Names(drama).Should().Equal("Arrival", "Heat");
        Names(years).Should().Equal("Heat");
        genres.GetProperty("Items").EnumerateArray().Select(item => item.GetProperty("Name").GetString()).Should().Equal("Crime", "Drama", "Sci-Fi");
        genres.GetProperty("Items")[0].GetProperty("Type").GetString().Should().Be("Genre");
        Names(byId).Should().Equal("Heat");
        unknownId.GetProperty("TotalRecordCount").GetInt32().Should().Be(0);
        Names(unplayed).Should().Equal("Druga", "Treća");
        Names(played).Should().Equal("Prva");
        resumable.GetProperty("TotalRecordCount").GetInt32().Should().Be(0);
        legacy.GetProperty("Genres").EnumerateArray().Select(item => item.GetString()).Should().Equal("Crime", "Drama", "Sci-Fi");
        legacy.GetProperty("Years").EnumerateArray().Select(item => item.GetInt32()).Should().Equal(2016, 1995);
        legacy.GetProperty("OfficialRatings").EnumerateArray().Select(item => item.GetString()).Should().Equal("R");
        filters2.GetProperty("Genres").EnumerateArray().Select(item => item.GetProperty("Name").GetString()).Should().Equal("Crime", "Drama", "Sci-Fi");
        filters2.GetProperty("Genres")[0].GetProperty("Id").GetString().Should().Be(crimeId);
    }

    /// <summary>Verifies certification and provider filters on both ports, empty invalid filters, and name-only diagnostic logging.</summary>
    [Fact]
    public async Task Items_RatingsAndProviderIds_AreSharedAndUnknownFilterLogsOnce()
    {
        using var logs = new CollectingLoggerProvider();
        await using var host = await CompatHost.StartAsync(logs);
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        var filtered = await host.GetJsonAsync(
            "/Items?IncludeItemTypes=Movie&OfficialRatings=pg%7Cr&AnyProviderIdEquals=IMDb.949,TMDB.949&Limit=1&HasParentalRating=private-value", token);
        var second = await host.GetJsonAsync(
            $"/Users/{host.AdminProfileId:N}/Items?IncludeItemTypes=Movie&OfficialRatings=R&AnyProviderIdEquals=tmdb.949&hasparentalrating=another-value", token);
        using var native = JsonDocument.Parse(await host.Running.Client.GetStringAsync(
            "/api/v1/items?type=movie&officialRating=PG,r&providerId=tmdb.949&pageSize=1", Cancel));
        var empty = await host.GetJsonAsync("/Items?IncludeItemTypes=Movie&AnyProviderIdEquals=invalid", token);
        var malformedGenre = await host.GetJsonAsync("/Items?IncludeItemTypes=Movie&GenreIds=invalid", token);

        foreach (var result in new[] { filtered, second })
        {
            result.GetProperty("TotalRecordCount").GetInt32().Should().Be(1);
            result.GetProperty("Items")[0].GetProperty("Name").GetString().Should().Be("Heat");
        }

        native.RootElement.GetProperty("totalItems").GetInt32().Should().Be(1);
        native.RootElement.GetProperty("items")[0].GetProperty("title").GetString().Should().Be("Heat");
        empty.GetProperty("TotalRecordCount").GetInt32().Should().Be(0);
        malformedGenre.GetProperty("TotalRecordCount").GetInt32().Should().Be(0);
        var diagnostic = logs.Entries.Should().ContainSingle(entry => entry.Category == "Stratos.Plugin.JellyfinCompat.Items"
            && entry.Message.Contains("HasParentalRating", StringComparison.OrdinalIgnoreCase)).Subject;
        diagnostic.Level.Should().Be(LogLevel.Debug);
        diagnostic.Message.Should().NotContain("private-value").And.NotContain("another-value");
    }

    /// <summary>Verifies that a music artist filters both ports and that an inaccessible library returns no credits.</summary>
    [Fact]
    public async Task Items_ArtistIds_ReturnVisibleAlbumsAndTracks()
    {
        await using var host = await CompatHost.StartAsync();
        var services = host.Running.App.Services;
        var root = LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Local, $"/media/{Guid.NewGuid():N}").Value;
        var library = Library.Create(Guid.CreateVersion7(), "Music", MediaType.Music, [root], "stratos.plugin.music", _added).Value;
        (await services.GetRequiredService<ILibraryRepository>().AddAsync(library, Cancel)).IsSuccess.Should().BeTrue();
        var items = services.GetRequiredService<IMediaItemRepository>();
        var album = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Album, "Album", _added).Value;
        var track = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Track, "Track", _added, album.Id,
            rootId: root.Id, path: "track.flac").Value;
        var decoy = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Album, "Uncredited", _added).Value;
        foreach (var item in new[] { album, track, decoy })
        {
            (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        }

        var store = services.GetRequiredService<IMusicStore>();
        var artist = await store.EnsureArtistAsync(MusicArtist.FromCredit(Guid.CreateVersion7(), library.Id, new ArtistCredit("Artist"), _added), Cancel);
        await store.SaveAlbumAsync(new AlbumDetails(album.Id, library.Id, "album", artist.Name) { ArtistIds = [artist.Id] }, Cancel);
        await store.SaveTrackAsync(new TrackDetails(track.Id) { Artists = [new TrackArtist(artist.Id, ArtistRole.Artist)] }, Cancel);

        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var path = $"/Items?ArtistIds={artist.Id:N}&IncludeItemTypes=MusicAlbum,Audio&Recursive=true";
        var filtered = await host.GetJsonAsync(path, token);
        using var native = JsonDocument.Parse(await host.Running.Client.GetStringAsync($"/api/v1/items?artistId={artist.Id}&recursive=true", Cancel));
        await host.CreateGuestAsync();
        var guest = await host.TokenAsync(GuestEmail, GuestPassword);
        var hidden = await host.GetJsonAsync(path, guest);

        filtered.GetProperty("Items").EnumerateArray().Select(item => item.GetProperty("Type").GetString()).Should().Equal("MusicAlbum", "Audio");
        native.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).Should().Equal(album.Id, track.Id);
        hidden.GetProperty("TotalRecordCount").GetInt32().Should().Be(0);
    }

    /// <summary>
    /// Verifies the visibility filter (D-13, JFC-03a acceptance): a profile of an account without library access sees no view,
    /// no item in any list, and answers 404 for every item of the libraries; granting one library shows exactly that one.
    /// </summary>
    [Fact]
    public async Task Browse_ProfileWithoutLibraryAccess_SeesNothingUntilGranted()
    {
        // Arrange
        await using var host = await CompatHost.StartAsync();
        var guestProfile = await host.CreateGuestAsync();
        var token = await host.TokenAsync(GuestEmail, GuestPassword);
        var show = host.Show.Id.ToString("N");

        // Act
        var viewsBefore = await host.GetJsonAsync("/UserViews", token);
        var everything = await host.GetJsonAsync("/Items?Recursive=true", token);
        var inLibrary = await host.GetJsonAsync($"/Users/{guestProfile:N}/Items?ParentId={host.Films.Id:N}&Recursive=true", token);
        var latest = await host.GetJsonAsync($"/Items/Latest?ParentId={host.Films.Id:N}", token);
        var latestAll = await host.GetJsonAsync("/Items/Latest", token);
        var byIds = await host.GetJsonAsync($"/Items?Ids={host.Heat.Id:N},{host.EpisodeS1E1.Id:N}", token);
        var urls = new[]
        {
            $"/Items/{host.Heat.Id:N}",
            $"/Users/{guestProfile:N}/Items/{host.Heat.Id:N}",
            $"/Items/{host.Films.Id:N}",
            $"/Items/{host.EpisodeS1E1.Id:N}",
            $"/Shows/{show}/Seasons",
            $"/Shows/{show}/Episodes",
        };
        var before = new List<HttpStatusCode>();
        foreach (var url in urls)
        {
            using var response = await host.GetAsync(url, token);
            before.Add(response.StatusCode);
        }

        await host.GrantAsync(host.Films);
        var viewsAfter = await host.GetJsonAsync("/UserViews", token);
        using var granted = await host.GetAsync($"/Items/{host.Heat.Id:N}", token);
        using var stillHidden = await host.GetAsync($"/Items/{host.EpisodeS1E1.Id:N}", token);

        // Assert
        viewsBefore.GetProperty("Items").GetArrayLength().Should().Be(0);
        everything.GetProperty("TotalRecordCount").GetInt32().Should().Be(0);
        inLibrary.GetProperty("Items").GetArrayLength().Should().Be(0);
        latest.GetArrayLength().Should().Be(0);
        latestAll.GetArrayLength().Should().Be(0);
        byIds.GetProperty("Items").GetArrayLength().Should().Be(0);
        before.Should().OnlyContain(status => status == HttpStatusCode.NotFound);
        viewsAfter.GetProperty("Items").EnumerateArray().Select(view => view.GetProperty("Name").GetString()).Should().Equal("Filmovi");
        granted.StatusCode.Should().Be(HttpStatusCode.OK);
        stillHidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies that another user's id in the path answers 404 and that browsing needs a token.</summary>
    [Fact]
    public async Task Browse_OtherUsersIdOrNoToken_IsRefused()
    {
        // Arrange
        await using var host = await CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var someoneElse = Guid.CreateVersion7();

        // Act
        using var items = await host.GetAsync($"/Users/{someoneElse:N}/Items", token);
        using var item = await host.GetAsync($"/Users/{someoneElse:N}/Items/{host.Heat.Id:N}", token);
        using var latest = await host.GetAsync($"/Users/{someoneElse:N}/Items/Latest", token);
        using var anonymousItems = await host.GetAsync("/Items", null);
        using var anonymousViews = await host.GetAsync("/UserViews", null);

        // Assert
        new[] { items, item, latest }.Select(response => response.StatusCode).Should().OnlyContain(status => status == HttpStatusCode.NotFound);
        new[] { anonymousItems, anonymousViews }.Select(response => response.StatusCode).Should().OnlyContain(status => status == HttpStatusCode.Unauthorized);
    }

    private const long HeatDurationMs = 170 * 60 * 1000;

    internal sealed class CompatHost : IAsyncDisposable
    {
        private readonly TestHost _host;

        private CompatHost(TestHost host, RunningHost running, HttpClient compat)
        {
            _host = host;
            Running = running;
            Compat = compat;
        }

        public RunningHost Running { get; }

        public HttpClient Compat { get; }

        public Guid AdminProfileId { get; private set; }

        public Library Films { get; private set; } = null!;

        public Library Series { get; private set; } = null!;

        public MediaItem Arrival { get; private set; } = null!;

        public MediaItem Heat { get; private set; } = null!;

        public MediaItem Show { get; private set; } = null!;

        public MediaItem Season1 { get; private set; } = null!;

        public MediaItem Season2 { get; private set; } = null!;

        public MediaItem EpisodeS1E1 { get; private set; } = null!;

        public MediaItem EpisodeS1E2 { get; private set; } = null!;

        public static async Task<CompatHost> StartAsync(ILoggerProvider? logs = null)
        {
            var port = GetFreePort();
            var host = TestHost.Create([$"--urls=http://127.0.0.1:0;http://127.0.0.1:{port}", $"--Plugins:jellyfin_compat:HttpPort={port}"]);
            if (logs is not null)
            {
                host.Builder.Logging.AddProvider(logs).AddFilter("Stratos.Plugin.JellyfinCompat.Items", LogLevel.Debug);
            }

            var running = await host.StartAsync(cancellationToken: Cancel);
            var server = new CompatHost(host, running, new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") });
            server.AdminProfileId = (await running.SignInAsAdminAsync(Cancel)).ProfileId!.Value;
            await server.SeedAsync();
            return server;
        }

        public Task<HttpResponseMessage> SignInAsync(string userName, string password)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/Users/AuthenticateByName")
            {
                Content = new StringContent(JsonSerializer.Serialize(new { Username = userName, Pw = password }), Encoding.UTF8, "application/json"),
            };
            request.Headers.TryAddWithoutValidation("Authorization", Header);
            return Compat.SendAsync(request, Cancel);
        }

        public async Task<string> TokenAsync(string userName, string password)
        {
            using var response = await SignInAsync(userName, password);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));
            return document.RootElement.GetProperty("AccessToken").GetString()!;
        }

        public Task<HttpResponseMessage> GetAsync(string url, string? token)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (token is not null)
            {
                request.Headers.Add("X-Emby-Token", token);
            }

            return Compat.SendAsync(request, Cancel);
        }

        public Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? token, string? json = null)
        {
            var request = new HttpRequestMessage(method, url);
            if (token is not null)
            {
                request.Headers.Add("X-Emby-Token", token);
            }

            if (json is not null)
            {
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            return Compat.SendAsync(request, Cancel);
        }

        public async Task<JsonElement> GetJsonAsync(string url, string token)
        {
            using var response = await GetAsync(url, token);
            response.StatusCode.Should().Be(HttpStatusCode.OK, url);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));
            return document.RootElement.Clone();
        }

        public async Task<Guid> CreateGuestAsync()
        {
            await using var scope = Running.App.Services.CreateAsyncScope();
            var created = await scope.ServiceProvider.GetRequiredService<CreateAccountHandler>()
                .HandleAsync(new CreateAccountRequest(GuestEmail, GuestPassword, "Gost"), Cancel);
            created.IsSuccess.Should().BeTrue();
            var account = (await scope.ServiceProvider.GetRequiredService<IAccountRepository>().GetByEmailAsync(GuestEmail, Cancel))!;
            return account.Profiles[0].Id;
        }

        public async Task GrantAsync(Library library)
        {
            await using var scope = Running.App.Services.CreateAsyncScope();
            var account = (await scope.ServiceProvider.GetRequiredService<IAccountRepository>().GetByEmailAsync(GuestEmail, Cancel))!;
            var result = await scope.ServiceProvider.GetRequiredService<SetLibraryAccessHandler>()
                .HandleAsync(account.Id, new SetLibraryAccessRequest(false, [library.Id]), Cancel);
            result.IsSuccess.Should().BeTrue();
        }

        public async ValueTask DisposeAsync()
        {
            Compat.Dispose();
            await Running.DisposeAsync();
            _host.Dispose();
        }

        private static int GetFreePort()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        // The items are written through the repositories, as the scan would: this test is about what the compat port makes of them.
        private async Task SeedAsync()
        {
            await using var scope = Running.App.Services.CreateAsyncScope();
            var libraries = scope.ServiceProvider.GetRequiredService<ILibraryRepository>();
            var items = scope.ServiceProvider.GetRequiredService<IMediaItemRepository>();
            Films = await AddLibraryAsync(libraries, "Filmovi", LibraryContent.Films);
            Series = await AddLibraryAsync(libraries, "Serije", LibraryContent.Series);

            Arrival = await AddAsync(items, Films, ItemKind.Movie, "Arrival", year: 2016, durationMs: 116 * 60 * 1000, path: "Arrival (2016)/Arrival (2016).mkv", added: _added);
            Heat = await AddAsync(
                items,
                Films,
                ItemKind.Movie,
                "Heat",
                year: 1995,
                durationMs: HeatDurationMs,
                path: "Heat (1995)/Heat (1995).mkv",
                added: _added.AddDays(1),
                externalIds: ExternalIds.Create(new Dictionary<string, string> { ["tmdb"] = "949" }).Value,
                ratings: [ContentRating.Create("US", "R", 17).Value]);
            await items.ReplaceStreamsAsync(
                Heat.Id,
                [MediaStream.Create(0, MediaStreamKind.Video, "h264", width: 1920, height: 1080, frameRate: 24).Value, MediaStream.Create(1, MediaStreamKind.Audio, "aac", language: "eng", channels: 6, isDefault: true).Value],
                CancellationToken.None);

            Show = await AddAsync(items, Series, ItemKind.Series, "Svemirska patrola", year: 2019, added: _added.AddDays(2));
            Season2 = await AddAsync(items, Series, ItemKind.Season, "Season 2", parentId: Show.Id, index: 2);
            Season1 = await AddAsync(items, Series, ItemKind.Season, "Season 1", parentId: Show.Id, index: 1);
            EpisodeS1E2 = await AddAsync(items, Series, ItemKind.Episode, "Druga", parentId: Season1.Id, index: 2, durationMs: 40 * 60 * 1000, path: "Show/Season 1/Show S01E02.mkv");
            EpisodeS1E1 = await AddAsync(items, Series, ItemKind.Episode, "Prva", parentId: Season1.Id, index: 1, durationMs: 40 * 60 * 1000, path: "Show/Season 1/Show S01E01.mkv");
            await AddAsync(items, Series, ItemKind.Episode, "Treća", parentId: Season2.Id, index: 1, durationMs: 40 * 60 * 1000, path: "Show/Season 2/Show S02E01.mkv");

            // The admin played the first episode: a season's unplayed count and the episode's state follow.
            var state = PlaybackState.Create(AdminProfileId, EpisodeS1E1.Id, 2_400_000, true, _added).Value;
            await scope.ServiceProvider.GetRequiredService<IPlaybackStateRepository>().SaveAsync(state, CancellationToken.None);
        }

        private static async Task<Library> AddLibraryAsync(ILibraryRepository libraries, string name, LibraryContent content)
        {
            var root = LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Local, $"/media/{Guid.NewGuid():N}").Value;
            var library = Library.Create(Guid.CreateVersion7(), name, MediaType.Video, [root], "stratos.plugin.video", _added, content: content).Value;
            (await libraries.AddAsync(library, CancellationToken.None)).IsSuccess.Should().BeTrue();
            return library;
        }

        private static async Task<MediaItem> AddAsync(
            IMediaItemRepository items,
            Library library,
            ItemKind kind,
            string title,
            Guid? parentId = null,
            int? index = null,
            int? year = null,
            long? durationMs = null,
            string? path = null,
            DateTimeOffset? added = null,
            ExternalIds? externalIds = null,
            IEnumerable<ContentRating>? ratings = null)
        {
            var item = MediaItem.Create(
                Guid.CreateVersion7(),
                library.Id,
                kind,
                title,
                added ?? _added,
                parentId,
                year: year,
                rootId: path is null ? null : library.Roots[0].Id,
                path: path,
                durationMs: durationMs,
                externalIds: externalIds,
                ratings: ratings,
                indexNumber: index).Value;
            (await items.AddAsync(item, CancellationToken.None)).IsSuccess.Should().BeTrue();
            return item;
        }
    }
}
