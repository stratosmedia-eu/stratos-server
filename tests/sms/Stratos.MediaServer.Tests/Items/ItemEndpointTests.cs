// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Items;
using Stratos.Core.Scanning;
using Stratos.MediaServer.Tests.Auth;
using Stratos.MediaServer.Tests.Images;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Items;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Playback;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Items;

/// <summary>
/// The item API end to end (VID-05): a folder with two films and a show is scanned through the Video plugin and read through
/// <c>/api/v1/items</c> and <c>/api/v1/search</c> as the admin and as a guest who may see no library. Covers paging, sorting, filtering,
/// the detail with streams, the newest row, search, bad parameters, and that a hidden library never leaks.
/// </summary>
public sealed class ItemEndpointTests : IDisposable
{
    private const string GuestEmail = "guest@example.test";
    private const string GuestPassword = "Plava-Kruska-2026!";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-item-tests-{Guid.NewGuid():N}");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies the list: the title order by default, descending order, paging with totals, the type filter, children of a parent, and the images of an item.</summary>
    [Fact]
    public async Task List_PagedSortedAndFiltered_ReturnsTheSliceAndTheTotals()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);

        // Act
        var all = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, $"/api/v1/items?parentId={world.LibraryId}");
        var descending = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, $"/api/v1/items?parentId={world.LibraryId}&sort=title&order=desc");
        var secondPage = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, $"/api/v1/items?parentId={world.LibraryId}&page=2&pageSize=1");
        var movies = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, $"/api/v1/items?parentId={world.LibraryId}&type=movie");
        var episodes = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, $"/api/v1/items?parentId={world.SeriesLibraryId}&recursive=true&type=Episode");
        var children = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, $"/api/v1/items?parentId={world.Series.Id}");

        // Assert
        all.Items.Select(item => item.Title).Should().Equal("Alien", "Matrix");
        (all.Page, all.PageSize, all.TotalItems, all.TotalPages).Should().Be((1, 20, 2, 1));
        descending.Items.Select(item => item.Title).Should().Equal("Matrix", "Alien");
        secondPage.Items.Select(item => item.Title).Should().Equal("Matrix");
        (secondPage.TotalItems, secondPage.TotalPages).Should().Be((2, 2));
        movies.Items.Select(item => item.Title).Should().Equal("Alien", "Matrix");
        episodes.Items.Should().ContainSingle().Which.Should().Match<MediaItemSummaryDto>(episode => episode.SeasonNumber == 1 && episode.EpisodeNumber == 1 && episode.SeriesTitle == "Show");
        children.Items.Should().ContainSingle().Which.Kind.Should().Be(ItemKind.Season);
        all.Items.Single(item => item.Title == "Matrix").Images.Should().ContainSingle().Which.Type.Should().Be(ImageType.Primary);
    }

    /// <summary>Verifies that the native A–Z index agrees with the item list and hides a library from an ungranted profile.</summary>
    [Fact]
    public async Task LibraryLetters_MovieSortTitleCountsMatchFilteredLists()
    {
        await using var world = await World.StartAsync(_folder);
        await using var scope = world.Services.CreateAsyncScope();
        var items = scope.ServiceProvider.GetRequiredService<IMediaItemRepository>();
        foreach (var (title, sortTitle) in new[] { ("Æon Flux", "Æon Flux"), ("The Elite", "Élite"), ("12 Monkeys", "12 Monkeys") })
        {
            var item = MediaItem.Create(Guid.CreateVersion7(), world.LibraryId, ItemKind.Movie, title, world.Matrix.DateAdded, sortTitle: sortTitle).Value;
            (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        }

        var index = $"/api/v1/libraries/{world.LibraryId}/letters?type=movie";
        var list = $"/api/v1/items?parentId={world.LibraryId}&type=movie";
        var letters = await Get<IReadOnlyList<LibraryLetterDto>>(world.Client, index);
        letters.Should().Equal(new LibraryLetterDto("#", 1), new LibraryLetterDto("A", 2), new LibraryLetterDto("E", 1), new LibraryLetterDto("M", 1));
        foreach (var letter in letters)
        {
            var page = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, list + $"&pageSize=1&nameStartsWith={Uri.EscapeDataString(letter.Letter)}");
            page.TotalItems.Should().Be(letter.ItemCount);
            page.Items.Should().ContainSingle();
        }

        var other = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, list + "&nameLessThan=A");
        other.Items.Should().ContainSingle().Which.Title.Should().Be("12 Monkeys");
        var noShows = await Get<IReadOnlyList<LibraryLetterDto>>(world.Client, $"/api/v1/libraries/{world.LibraryId}/letters?type=series");
        noShows.Should().BeEmpty();
        using var guest = await world.GuestAsync();
        using var hiddenIndex = await guest.GetAsync(index, Cancel);
        hiddenIndex.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var badType = await world.Client.GetAsync($"/api/v1/libraries/{world.LibraryId}/letters?type=not%20a%20kind", Cancel);
        badType.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>Verifies that a tagged item lists its tags (omitted when it has none) and that the tag filter finds it in any letter case (ORG-02).</summary>
    [Fact]
    public async Task List_FolderTag_ShowsTagsAndFiltersByThem()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        await using (var scope = world.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<Stratos.Core.Items.Tags.IItemFolderTagStore>()
                .ReplaceAsync(world.Matrix.Id, Stratos.Core.Items.Tags.FolderTag.From(["Korean"]), Cancel);
        }

        // Act
        var found = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, $"/api/v1/items?parentId={world.LibraryId}&tag=korean");
        var all = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, $"/api/v1/items?parentId={world.LibraryId}");

        // Assert
        found.Items.Should().ContainSingle().Which.Tags.Should().Equal("Korean");
        all.Items.Single(item => item.Title == "Alien").Tags.Should().BeNull();
    }

    /// <summary>Verifies that rating, duration, release date and play count sorts are accepted in both orders.</summary>
    /// <param name="query">The query string with the sort key and order.</param>
    [Theory]
    [InlineData("sort=communityRating")]
    [InlineData("sort=communityRating&order=desc")]
    [InlineData("sort=duration")]
    [InlineData("sort=duration&order=desc")]
    [InlineData("sort=releaseDate")]
    [InlineData("sort=releaseDate&order=desc")]
    [InlineData("sort=playCount")]
    [InlineData("sort=playCount&order=desc")]
    public async Task ItemQuery_MetadataSorts_AreAccepted(string query)
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);

        // Act
        using var response = await world.Client.GetAsync($"/api/v1/items?parentId={world.LibraryId}&{query}", Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK, query);
    }

    /// <summary>Verifies that bad parameters are 400 problems that name the parameter.</summary>
    /// <param name="query">The query string.</param>
    /// <param name="field">The parameter the problem names.</param>
    [Theory]
    [InlineData("/api/v1/items?sort=colour", "sort")]
    [InlineData("/api/v1/items?order=sideways", "order")]
    [InlineData("/api/v1/items?type=not%20a%20kind", "type")]
    [InlineData("/api/v1/items?nameLessThan=A%00B", "nameLessThan")]
    [InlineData("/api/v1/items?pageSize=0", "page")]
    [InlineData("/api/v1/items?pageSize=101", "page")]
    [InlineData("/api/v1/items/latest?limit=0", "limit")]
    [InlineData("/api/v1/search", "q")]
    [InlineData("/api/v1/search?q=%20", "q")]
    public async Task ItemQuery_BadParameters_AreValidationProblems(string query, string field)
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);

        // Act
        using var response = await world.Client.GetAsync(query, Cancel);
        var body = await response.Content.ReadAsStringAsync(Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        body.Should().Contain($"\"{field}\"");
    }

    /// <summary>Verifies the detail: container, size, streams in file order, and the 404 of an unknown item.</summary>
    [Fact]
    public async Task Detail_ItemWithStreams_ReturnsThemAndUnknownIsNotFound()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        await using (var scope = world.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IMediaItemRepository>().ReplaceStreamsAsync(
                world.Matrix.Id,
                [MediaStream.Create(0, MediaStreamKind.Video, "hevc", width: 1920, height: 1080, hdr: HdrFormat.Hdr10).Value, MediaStream.Create(1, MediaStreamKind.Audio, "eac3", channels: 6, language: "eng", isDefault: true).Value],
                Cancel);
        }

        // Act
        var detail = await Get<MediaItemDetailDto>(world.Client, $"/api/v1/items/{world.Matrix.Id}");
        using var missing = await world.Client.GetAsync($"/api/v1/items/{Guid.CreateVersion7()}", Cancel);

        // Assert
        detail.Title.Should().Be("Matrix");
        detail.Year.Should().Be(1999);
        detail.SizeBytes.Should().Be(4);
        detail.Container.Should().NotBeNullOrEmpty();
        detail.Streams.Select(stream => (stream.Index, stream.Codec)).Should().Equal((0, "hevc"), (1, "eac3"));
        detail.Streams[0].Hdr.Should().Be(HdrFormat.Hdr10);
        detail.Images.Should().ContainSingle();
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies the newest row: only movies and episodes, newest first, limited, and restricted to a library.</summary>
    [Fact]
    public async Task Latest_NewestFirst_OnlyMoviesAndEpisodes()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);

        // Act
        var latest = await Get<MediaItemSummaryDto[]>(world.Client, "/api/v1/items/latest");
        var limited = await Get<MediaItemSummaryDto[]>(world.Client, $"/api/v1/items/latest?libraryId={world.LibraryId}&limit=2");

        // Assert
        latest.Select(item => item.Kind).Should().OnlyContain(kind => kind == ItemKind.Movie || kind == ItemKind.Episode);
        latest.Should().HaveCount(3);
        latest.Select(item => item.DateAdded).Should().BeInDescendingOrder();
        limited.Should().HaveCount(2);
    }

    /// <summary>Verifies the search: part of a title in any case, kinds, paging, and that seasons are not offered.</summary>
    [Fact]
    public async Task Search_PartOfATitle_FindsItemsWithImages()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);

        // Act
        var found = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, "/api/v1/search?q=ATRI");
        var shows = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, "/api/v1/search?q=sho&type=series");
        var seasons = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, "/api/v1/search?q=season");
        var none = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, "/api/v1/search?q=zzzz");

        // Assert
        found.Items.Should().ContainSingle().Which.Title.Should().Be("Matrix");
        found.Items[0].Images.Should().NotBeEmpty();
        shows.Items.Should().ContainSingle().Which.Kind.Should().Be(ItemKind.Series);
        seasons.TotalItems.Should().Be(0);
        none.TotalItems.Should().Be(0);
    }

    /// <summary>
    /// Verifies the genre list (CAPI-16): names with item counts by name, the library and type filters, a bad type as a 400, the
    /// genres on list items, and that a guest who sees no library gets an empty list and a 404 for a library it may not see.
    /// </summary>
    [Fact]
    public async Task Genres_ListAndListItems_CarryGenresAndRespectVisibility()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        await using (var scope = world.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<Stratos.Core.Items.Texts.IItemTextStore>().SetAsync(
                new Stratos.Core.Items.Texts.ItemTexts(world.Matrix.Id, null, null, null, null, ["Sci-Fi", "Action"], "tmdb", DateTimeOffset.UnixEpoch), Cancel);
        }

        using var guest = await world.GuestAsync();

        // Act
        var all = await Get<ItemGenreDto[]>(world.Client, "/api/v1/genres");
        var inLibrary = await Get<ItemGenreDto[]>(world.Client, $"/api/v1/genres?libraryId={world.LibraryId}&type=movie");
        var series = await Get<ItemGenreDto[]>(world.Client, "/api/v1/genres?type=series");
        var list = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, $"/api/v1/items?parentId={world.LibraryId}");
        using var badType = await world.Client.GetAsync("/api/v1/genres?type=not%20a%20kind!", Cancel);
        var guestAll = await Get<ItemGenreDto[]>(guest, "/api/v1/genres");
        using var guestLibrary = await guest.GetAsync($"/api/v1/genres?libraryId={world.LibraryId}", Cancel);

        // Assert
        all.Should().Equal(new ItemGenreDto("Action", 1), new ItemGenreDto("Sci-Fi", 1));
        inLibrary.Should().Equal(all);
        series.Should().BeEmpty();
        list.Items.Single(item => item.Title == "Matrix").Genres.Should().Equal("Sci-Fi", "Action");
        list.Items.Single(item => item.Title == "Alien").Genres.Should().BeNull("an item without genres omits the member");
        badType.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        guestAll.Should().BeEmpty();
        guestLibrary.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// Verifies the CAPI-05 list filters over HTTP: genre (any case, comma separated), isPlayed, inWatchlist and the year range combine
    /// with the parent, every bad value is a 400 naming the field, and /items/filters lists the genres, years and ratings below a parent
    /// and keeps a hidden library a 404.
    /// </summary>
    [Fact]
    public async Task List_FiltersAndFilterValues_NarrowTheListAndNameBadFields()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        await using (var scope = world.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<Stratos.Core.Items.Texts.IItemTextStore>().SetAsync(
                new Stratos.Core.Items.Texts.ItemTexts(world.Matrix.Id, null, null, null, null, ["Sci-Fi", "Action"], "tmdb", DateTimeOffset.UnixEpoch), Cancel);
        }

        using var guest = await world.GuestAsync();
        var parent = $"/api/v1/items?parentId={world.LibraryId}";

        // Act
        var scifi = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, parent + "&genre=sci-fi,Western");
        var western = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, parent + "&genre=Western");
        var unplayed = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, parent + "&isPlayed=false");
        var played = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, parent + "&isPlayed=true");
        var listed = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, parent + "&inWatchlist=true");
        var farFuture = await Get<PagedResult<MediaItemSummaryDto>>(world.Client, parent + "&year.gte=3000");
        var filters = await Get<ItemFiltersDto>(world.Client, $"/api/v1/items/filters?parentId={world.LibraryId}");
        var anywhere = await Get<ItemFiltersDto>(world.Client, "/api/v1/items/filters");
        var guestFilters = await Get<ItemFiltersDto>(guest, "/api/v1/items/filters");
        using var guestParent = await guest.GetAsync($"/api/v1/items/filters?parentId={world.LibraryId}", Cancel);
        var bad = new Dictionary<string, string>
        {
            ["isPlayed"] = "maybe",
            ["inWatchlist"] = "1x",
            ["year"] = "abc",
            ["year.gte"] = "-5",
            ["year.lte"] = "99999",
            ["genre"] = ",",
        };

        // Assert
        scifi.Items.Select(item => item.Title).Should().Equal("Matrix");
        western.TotalItems.Should().Be(0);
        unplayed.TotalItems.Should().Be(2);
        played.TotalItems.Should().Be(0);
        listed.TotalItems.Should().Be(0);
        farFuture.TotalItems.Should().Be(0);
        filters.Genres.Should().Equal(new ItemGenreDto("Action", 1), new ItemGenreDto("Sci-Fi", 1));
        anywhere.Genres.Should().Equal(filters.Genres);
        guestFilters.Genres.Should().BeEmpty();
        guestParent.StatusCode.Should().Be(HttpStatusCode.NotFound);
        foreach (var (name, value) in bad)
        {
            using var response = await world.Client.GetAsync($"{parent}&{name}={value}", Cancel);
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest, name);
            (await response.Content.ReadAsStringAsync(Cancel)).Should().Contain(name);
        }

        using var yearOrder = await world.Client.GetAsync($"{parent}&year.gte=2000&year.lte=1990", Cancel);
        yearOrder.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var yearMix = await world.Client.GetAsync($"{parent}&year=2000&year.gte=1990", Cancel);
        yearMix.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// Verifies the visibility filter on every endpoint: a profile with no library gets empty lists and 404s for detail, a
    /// library it may not see, and the images, and the search never finds a title of a hidden library.
    /// </summary>
    [Fact]
    public async Task Guest_WithoutLibraryAccess_NeverSeesItems()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        using var guest = await world.GuestAsync();

        // Act
        var list = await Get<PagedResult<MediaItemSummaryDto>>(guest, "/api/v1/items");
        var inLibrary = await Get<PagedResult<MediaItemSummaryDto>>(guest, $"/api/v1/items?parentId={world.LibraryId}&recursive=true");
        var latest = await Get<MediaItemSummaryDto[]>(guest, "/api/v1/items/latest");
        var search = await Get<PagedResult<MediaItemSummaryDto>>(guest, "/api/v1/search?q=matrix");
        using var detail = await guest.GetAsync($"/api/v1/items/{world.Matrix.Id}", Cancel);
        using var latestOfLibrary = await guest.GetAsync($"/api/v1/items/latest?libraryId={world.LibraryId}", Cancel);
        using var anonymous = await new HttpClient { BaseAddress = world.Client.BaseAddress }.GetAsync("/api/v1/search?q=matrix", Cancel);

        // Assert
        list.TotalItems.Should().Be(0);
        inLibrary.TotalItems.Should().Be(0);
        latest.Should().BeEmpty();
        search.TotalItems.Should().Be(0);
        detail.StatusCode.Should().Be(HttpStatusCode.NotFound);
        latestOfLibrary.StatusCode.Should().Be(HttpStatusCode.NotFound);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private static async Task<T> Get<T>(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url, Cancel);
        response.StatusCode.Should().Be(HttpStatusCode.OK, url);
        return (await response.Content.ReadFromJsonAsync<T>(StratosJson.Options, Cancel))!;
    }

    // A started host with a scanned library: Alien, Matrix (with a poster), and Show with one episode.
    private sealed class World : IAsyncDisposable
    {
        private readonly TestHost _host;
        private readonly RunningHost _running;

        private World(TestHost host, RunningHost running)
        {
            _host = host;
            _running = running;
        }

        public HttpClient Client => _running.Client;

        public IServiceProvider Services => _running.App.Services;

        public Guid LibraryId { get; private set; }

        public Guid SeriesLibraryId { get; private set; }

        public MediaItem Matrix { get; private set; } = null!;

        public MediaItem Series { get; private set; } = null!;

        public static async Task<World> StartAsync(string folder)
        {
            string[] files = ["films/Alien (1979)/Alien (1979).mkv", "films/Matrix (1999)/Matrix (1999).mkv", "series/Show (2019)/Season 1/Show S01E01.mkv"];
            foreach (var file in files)
            {
                var target = Path.Combine(folder, file);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                await File.WriteAllBytesAsync(target, [0, 1, 2, 3], Cancel);
            }

            await File.WriteAllBytesAsync(Path.Combine(folder, "films", "Matrix (1999)", "poster.jpg"), SkiaImageProcessorTests.Picture(600, 900), Cancel);

            var host = TestHost.Create();
            var running = await host.StartAsync(cancellationToken: Cancel);
            var world = new World(host, running);
            await running.SignInAsAdminAsync(Cancel);

            async Task<LibraryDto> CreateAsync(string name, string subfolder, Stratos.Sdk.Libraries.LibraryContent content)
            {
                using var created = await running.Client.PostAsJsonAsync(
                    "/api/v1/libraries",
                    new CreateLibraryRequest(name, MediaType.Video, [new LibraryRootDto(StorageKind.Local, Path.Combine(folder, subfolder))], content),
                    StratosJson.Options,
                    Cancel);
                return (await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
            }

            var library = await CreateAsync("Films", "films", Stratos.Sdk.Libraries.LibraryContent.Films);
            var seriesLibrary = await CreateAsync("Series", "series", Stratos.Sdk.Libraries.LibraryContent.Series);
            world.LibraryId = library.Id;
            world.SeriesLibraryId = seriesLibrary.Id;
            await using var scope = running.App.Services.CreateAsyncScope();
            var scanner = scope.ServiceProvider.GetRequiredService<LibraryScanService>();
            (await scanner.ScanAsync(new ScanRequest(library.Id), Cancel)).IsSuccess.Should().BeTrue();
            (await scanner.ScanAsync(new ScanRequest(seriesLibrary.Id), Cancel)).IsSuccess.Should().BeTrue();

            var top = await Get<PagedResult<MediaItemSummaryDto>>(running.Client, $"/api/v1/libraries/{library.Id}/items?pageSize=100");
            var topSeries = await Get<PagedResult<MediaItemSummaryDto>>(running.Client, $"/api/v1/libraries/{seriesLibrary.Id}/items?pageSize=100");
            var items = scope.ServiceProvider.GetRequiredService<IMediaItemRepository>();
            world.Matrix = (await items.GetByIdAsync(top.Items.Single(item => item.Title == "Matrix").Id, Cancel))!;
            world.Series = (await items.GetByIdAsync(topSeries.Items.Single(item => item.Kind == ItemKind.Series).Id, Cancel))!;
            return world;
        }

        public async Task<HttpClient> GuestAsync()
        {
            await using (var scope = Services.CreateAsyncScope())
            {
                var created = await scope.ServiceProvider.GetRequiredService<CreateAccountHandler>().HandleAsync(new CreateAccountRequest(GuestEmail, GuestPassword, "Gost"), Cancel);
                created.IsSuccess.Should().BeTrue();
            }

            var guest = new HttpClient { BaseAddress = Client.BaseAddress };
            var login = new SignInRequest(GuestEmail, GuestPassword, new DeviceInfoDto(Guid.CreateVersion7(), "Phone", "SMP", "1.0"));
            using var response = await guest.PostAsJsonAsync("/api/v1/auth/sign-in", login, StratosJson.Options, Cancel);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var tokens = (await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
            guest.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
            return guest;
        }

        public async ValueTask DisposeAsync()
        {
            await _running.DisposeAsync();
            _host.Dispose();
        }
    }
}
