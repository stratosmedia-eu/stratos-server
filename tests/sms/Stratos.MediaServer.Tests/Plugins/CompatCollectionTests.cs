// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Accounts;
using Stratos.Core.Collections;
using Stratos.Core.Items;
using Stratos.Core.Items.Images;
using Stratos.MediaServer.Tests.Auth;
using Stratos.MediaServer.Tests.Streaming;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Collections;
using Stratos.Sdk.Items;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>
/// Collections in the Jellyfin apps end to end (COLL-04), through the compat port: the "Collections" view, <c>BoxSet</c> items, the
/// titles of a collection, a library list that shows collections instead of their titles when the library says so and the app
/// does not opt out, and the visibility filter on all of it.
/// </summary>
public sealed class CompatCollectionTests : IDisposable
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-compat-coll-{Guid.NewGuid():N}");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>
    /// Verifies the views and the BoxSets: no "Collections" view without a collection, one with <c>boxsets</c> once there is one, the
    /// collection as a <c>BoxSet</c> with its visible titles counted, its page by id, its titles by <c>ParentId</c> in release order
    /// (whatever the app sorts by), and nothing of it for a profile that may see none of its titles.
    /// </summary>
    [Fact]
    public async Task BoxSets_ViewListPageAndMembers_FollowTheCollection()
    {
        // Arrange
        await using var world = await CompatPlaybackTests.CompatWorld.StartAsync(_folder);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        await world.Streams.GuestAsync();
        var guest = await world.TokenAsync(StreamWorld.GuestEmail, StreamWorld.GuestPassword);

        // Act
        var viewsBefore = await GetAsync(world, "/UserViews", token);
        var (_, collection) = await SeedAsync(world);
        await world.Streams.Services.GetRequiredService<ICollectionAutomationStore>().ReplaceImagesAsync(
            collection,
            [new ItemImage(collection, ImageType.Primary, 0, ImageSource.Remote, null, "https://image.example/p.jpg", "0123456789abcdef", "LEHV6nWB2yk8pyo0adR*.7kCMdnj", 600, 900, _now)],
            Cancel);
        var views = await GetAsync(world, "/UserViews", token);
        var viewId = Items(views).Single(view => view.GetProperty("CollectionType").GetString() == "boxsets").GetProperty("Id").GetString();
        var boxSets = await GetAsync(world, "/Items?IncludeItemTypes=BoxSet&Recursive=true&SortBy=SortName&StartIndex=0&Limit=100", token);
        var underView = await GetAsync(world, $"/Items?ParentId={viewId}&Recursive=true", token);
        var page = await GetAsync(world, $"/Items/{collection:N}", token);
        var members = await GetAsync(world, $"/Items?ParentId={collection:N}&SortBy=SortName&SortOrder=Descending&Recursive=true", token);
        var chosen = Items(members)[1].GetProperty("Id").GetString();
        var repository = world.Streams.Services.GetRequiredService<IMediaItemRepository>();
        var title = await repository.GetByIdAsync(Guid.Parse(chosen ?? string.Empty), Cancel);
        Assert.NotNull(title);
        (await repository.UpdateAsync(title.WithExternalId("tmdb", "42").Value, Cancel)).IsSuccess.Should().BeTrue();
        var providerMembers = await GetAsync(world, $"/Items?ParentId={collection:N}&AnyProviderIdEquals=tmdb.42&Limit=1", token);
        using var marked = await world.SendAsync(HttpMethod.Post, $"/UserFavoriteItems/{chosen}", token);
        var favoriteMembers = await GetAsync(world, $"/Items?ParentId={collection:N}&IsFavorite=true&Limit=1", token);
        var favoriteBoxSets = await GetAsync(world, "/Items?IncludeItemTypes=BoxSet&IsFavorite=true", token);
        var mixedFavorites = await GetAsync(world, "/Items?IncludeItemTypes=Movie,BoxSet&IsFavorite=true&Recursive=true", token);
        var matchingBoxSets = await GetAsync(world, "/Items?IncludeItemTypes=BoxSet&NameStartsWith=s", token);
        var missedBoxSets = await GetAsync(world, "/Items?IncludeItemTypes=BoxSet&NameLessThan=S", token);
        var matchingMembers = await GetAsync(world, $"/Items?ParentId={collection:N}&NameStartsWithOrGreater=Saga%202&Limit=1", token);
        var guestViews = await GetAsync(world, "/UserViews", guest);
        var guestBoxSets = await GetAsync(world, "/Items?IncludeItemTypes=BoxSet&Recursive=true", guest);
        using var guestPage = await world.SendAsync(HttpMethod.Get, $"/Items/{collection:N}", guest);
        var guestMembers = await GetAsync(world, $"/Items?ParentId={collection:N}", guest);

        // Assert
        CollectionTypes(viewsBefore).Should().NotContain("boxsets");
        var boxSet = Items(boxSets).Should().ContainSingle().Subject;
        (boxSet.GetProperty("Type").GetString(), boxSet.GetProperty("Name").GetString(), boxSet.GetProperty("ChildCount").GetInt32(), boxSet.GetProperty("IsFolder").GetBoolean())
            .Should().Be(("BoxSet", "Saga", 3, true));
        boxSet.GetProperty("Id").GetString().Should().Be(collection.ToString("N"));
        boxSet.GetProperty("ParentId").GetString().Should().Be(viewId);
        Items(underView).Select(item => item.GetProperty("Name").GetString()).Should().Equal("Saga");
        boxSet.GetProperty("ImageTags").GetProperty("Primary").GetString().Should().Be("0123456789abcdef", "the collection's artwork is its tile");
        page.GetProperty("Type").GetString().Should().Be("BoxSet");
        Items(members).Select(item => item.GetProperty("Name").GetString()).Should().Equal("Saga 1", "Saga 2", "Saga 3");
        members.GetProperty("TotalRecordCount").GetInt32().Should().Be(3);
        marked.StatusCode.Should().Be(HttpStatusCode.OK);
        Names(favoriteMembers).Should().Equal("Saga 2");
        favoriteMembers.GetProperty("TotalRecordCount").GetInt32().Should().Be(1);
        Items(favoriteBoxSets).Should().BeEmpty();
        Names(mixedFavorites).Should().Equal("Saga 2");
        Names(matchingBoxSets).Should().Equal("Saga");
        Names(missedBoxSets).Should().BeEmpty();
        Names(matchingMembers).Should().Equal("Saga 2");
        matchingMembers.GetProperty("TotalRecordCount").GetInt32().Should().Be(2);
        Names(providerMembers).Should().Equal("Saga 2");
        providerMembers.GetProperty("TotalRecordCount").GetInt32().Should().Be(1);
        CollectionTypes(guestViews).Should().NotContain("boxsets");
        Items(guestBoxSets).Should().BeEmpty();
        guestPage.StatusCode.Should().Be(HttpStatusCode.NotFound);
        Items(guestMembers).Should().BeEmpty();
    }

    /// <summary>
    /// Verifies <c>CollapseBoxSetItems</c>: with the library's switch on, the app's list of films shows the collection once instead
    /// of its three titles; <c>CollapseBoxSetItems=false</c>, a sort by date, a search, or the switch off give every film.
    /// </summary>
    [Fact]
    public async Task LibraryList_CollapseSwitchAndTheAppsFlag_DecideWhetherCollectionsReplaceTheirTitles()
    {
        // Arrange
        await using var world = await CompatPlaybackTests.CompatWorld.StartAsync(_folder);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var (libraryId, _) = await SeedAsync(world);
        var list = $"/Items?ParentId={libraryId:N}&IncludeItemTypes=Movie&Recursive=true&SortBy=SortName&SortOrder=Ascending";

        // Act
        var off = await GetAsync(world, list + "&CollapseBoxSetItems=true", token);
        using var switched = await world.Streams.Client.PutAsJsonAsync($"/api/v1/libraries/{libraryId}/collection-settings", new LibraryCollectionSettingsDto(false, 2, true), StratosJson.Options, Cancel);
        var on = await GetAsync(world, list + "&CollapseBoxSetItems=true&StartIndex=0&Limit=50", token);
        var withoutFlag = await GetAsync(world, list, token);
        var optedOut = await GetAsync(world, list + "&CollapseBoxSetItems=false", token);
        var byDate = await GetAsync(world, $"/Items?ParentId={libraryId:N}&IncludeItemTypes=Movie&Recursive=true&SortBy=DateCreated&SortOrder=Descending&CollapseBoxSetItems=true", token);
        var searched = await GetAsync(world, list + "&SearchTerm=Saga&CollapseBoxSetItems=true", token);
        var paged = await GetAsync(world, list + "&CollapseBoxSetItems=true&StartIndex=1&Limit=1", token);
        var withoutCount = await GetAsync(world, list + "&CollapseBoxSetItems=true&EnableTotalRecordCount=false&StartIndex=1&Limit=300", token);
        var optedOutWithoutCount = await GetAsync(world, list + "&CollapseBoxSetItems=false&EnableTotalRecordCount=false&Limit=300", token);

        // Assert
        switched.StatusCode.Should().Be(HttpStatusCode.OK);
        Names(off).Should().BeEquivalentTo("Alpha", "Gamma", "Saga 1", "Saga 2", "Saga 3", "Zeta");
        Names(on).Should().Equal("Alpha", "Gamma", "Saga", "Zeta");
        on.GetProperty("TotalRecordCount").GetInt32().Should().Be(4);
        Items(on).Select(item => item.GetProperty("Type").GetString()).Should().Equal("Movie", "Movie", "BoxSet", "Movie");
        Names(withoutFlag).Should().Equal("Alpha", "Gamma", "Saga", "Zeta");
        Names(optedOut).Should().HaveCount(6);
        Names(byDate).Should().HaveCount(6);
        Names(searched).Should().HaveCount(3, "a search is never collapsed");
        Names(paged).Should().Equal("Gamma");
        paged.GetProperty("TotalRecordCount").GetInt32().Should().Be(4);
        Names(withoutCount).Should().Equal("Gamma", "Saga", "Zeta");
        withoutCount.GetProperty("TotalRecordCount").GetInt32().Should().Be(0);
        optedOutWithoutCount.GetProperty("Items").GetRawText().Should().Be(optedOut.GetProperty("Items").GetRawText());
        optedOutWithoutCount.GetProperty("TotalRecordCount").GetInt32().Should().Be(0);
    }

    /// <summary>
    /// Verifies search with <c>BoxSet</c> among the types (GAPS #153): the Smart-TV fork's one request for every type finds the
    /// hyphenated series and no unrelated collection, a BoxSet-only search honours <c>SearchTerm</c>, a term that names the
    /// collection finds it and its titles in one list paged across both, and the native search finds the series too.
    /// </summary>
    [Fact]
    public async Task Search_WithBoxSetAmongTheTypes_HonoursTheSearchTerm()
    {
        // Arrange
        await using var world = await CompatPlaybackTests.CompatWorld.StartAsync(_folder);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        await SeedAsync(world);
        var series = MediaItem.Create(Guid.CreateVersion7(), world.Streams.LocalLibrary.Id, ItemKind.Series, "black-ish", _now).Value;
        (await world.Streams.Services.GetRequiredService<IMediaItemRepository>().AddAsync(series, Cancel)).IsSuccess.Should().BeTrue();
        const string forkTypes = "Book,Movie,Series,Season,Episode,Video,MusicVideo,Trailer,Program,Playlist,MusicArtist,MusicAlbum,Audio,PhotoAlbum,Photo,BoxSet,Folder";
        var me = (await GetAsync(world, "/Users/Me", token)).GetProperty("Id").GetString();
        var fork = $"/Users/{me}/Items?Limit=240&Recursive=true&IncludeItemTypes={forkTypes}&Fields=PrimaryImageAspectRatio,ProductionYear&searchTerm=";

        // Act
        var hyphenated = await GetAsync(world, fork + "black-ish", token);
        var boxSetOnly = await GetAsync(world, "/Items?IncludeItemTypes=BoxSet&Recursive=true&SearchTerm=black-ish", token);
        var boxSetNamed = await GetAsync(world, "/Items?IncludeItemTypes=BoxSet&Recursive=true&SearchTerm=SAGA", token);
        var saga = await GetAsync(world, fork + "saga", token);
        var sagaPage = await GetAsync(world, "/Items?IncludeItemTypes=BoxSet,Movie&Recursive=true&SearchTerm=saga&StartIndex=1&Limit=2", token);
        var native = await world.Streams.Client.GetFromJsonAsync<PagedResult<MediaItemSummaryDto>>("/api/v1/search?q=black-ish", StratosJson.Options, Cancel);

        // Assert
        Items(hyphenated).Select(item => (item.GetProperty("Type").GetString(), item.GetProperty("Name").GetString())).Should().Equal(("Series", "black-ish"));
        hyphenated.GetProperty("TotalRecordCount").GetInt32().Should().Be(1);
        Items(boxSetOnly).Should().BeEmpty();
        boxSetOnly.GetProperty("TotalRecordCount").GetInt32().Should().Be(0);
        Names(boxSetNamed).Should().Equal("Saga");
        Items(saga).Select(item => item.GetProperty("Type").GetString()).Should().Equal("BoxSet", "Movie", "Movie", "Movie");
        Names(saga).Should().Equal("Saga", "Saga 1", "Saga 2", "Saga 3");
        Names(sagaPage).Should().Equal("Saga 1", "Saga 2");
        sagaPage.GetProperty("TotalRecordCount").GetInt32().Should().Be(4);
        native!.Items.Should().ContainSingle().Which.Title.Should().Be("black-ish");
    }

    /// <summary>Verifies the same visible memberships on both APIs, including the series of an episode and Jellyfin paging.</summary>
    [Fact]
    public async Task ItemCollections_VisibleMemberships_AgreeAcrossApis()
    {
        await using var world = await CompatPlaybackTests.CompatWorld.StartAsync(_folder);
        var services = world.Streams.Services;
        var film = world.Streams.LocalFilm;
        var hiddenFilm = world.Streams.RemoteFilm;
        var series = MediaItem.Create(Guid.CreateVersion7(), film.LibraryId, ItemKind.Series, "Series", _now).Value;
        var season = MediaItem.Create(Guid.CreateVersion7(), film.LibraryId, ItemKind.Season, "Season", _now, series.Id).Value;
        var episode = MediaItem.Create(Guid.CreateVersion7(), film.LibraryId, ItemKind.Episode, "Episode", _now, season.Id).Value;
        var items = services.GetRequiredService<IMediaItemRepository>();
        foreach (var item in new[] { series, season, episode })
        {
            (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        }

        var accounts = services.GetRequiredService<IAccountRepository>();
        var adminAccount = await accounts.GetByEmailAsync(AdminSignIn.Email, Cancel);
        var ownerProfile = (adminAccount ?? throw new InvalidOperationException("Missing admin fixture account.")).Profiles[0].Id;
        var manual = Collection.Create(Guid.CreateVersion7(), null, "A Manual", null, null, CollectionOrder.Release, null, _now).Value;
        var automatic = Collection.Create(Guid.CreateVersion7(), null, "B Automatic", null, null, CollectionOrder.Release, new CollectionSource("tmdbCollection", "42"), _now).Value;
        var privateCollection = Collection.Create(Guid.CreateVersion7(), ownerProfile, "C Private", null, null, CollectionOrder.Release, null, _now).Value;
        var allHidden = Collection.Create(Guid.CreateVersion7(), null, "D Hidden", null, null, CollectionOrder.Release, null, _now).Value;
        manual.AddItems([film.Id, series.Id, hiddenFilm.Id], null, isAutomatic: false, _now).IsSuccess.Should().BeTrue();
        automatic.AddItems([film.Id], null, isAutomatic: true, _now).IsSuccess.Should().BeTrue();
        privateCollection.AddItems([film.Id, series.Id], null, isAutomatic: false, _now).IsSuccess.Should().BeTrue();
        allHidden.AddItems([hiddenFilm.Id], null, isAutomatic: false, _now).IsSuccess.Should().BeTrue();
        var repository = services.GetRequiredService<ICollectionRepository>();
        foreach (var collection in new[] { manual, automatic, privateCollection, allHidden })
        {
            await repository.AddAsync(collection, Cancel);
        }

        var guestNativeToken = await world.Streams.GuestAsync();
        var guestAccount = await accounts.GetByEmailAsync(StreamWorld.GuestEmail, Cancel);
        var guestId = (guestAccount ?? throw new InvalidOperationException("Missing guest fixture account.")).Id;
        await services.GetRequiredService<ILibraryAccessStore>().ReplaceAsync(guestId, [film.LibraryId], Cancel);
        using var native = world.Streams.WithToken(guestNativeToken);
        var compatToken = await world.TokenAsync(StreamWorld.GuestEmail, StreamWorld.GuestPassword);

        var filmNative = await native.GetFromJsonAsync<IReadOnlyList<CollectionDto>>($"/api/v1/items/{film.Id}/collections", StratosJson.Options, Cancel);
        var episodeNative = await native.GetFromJsonAsync<IReadOnlyList<CollectionDto>>($"/api/v1/items/{episode.Id}/collections", StratosJson.Options, Cancel);
        var filmCompat = await GetAsync(world, $"/Items/{film.Id:N}/Collections", compatToken);
        var episodeCompat = await GetAsync(world, $"/Items/{episode.Id:N}/Collections", compatToken);
        var paged = await GetAsync(world, $"/Items/{film.Id:N}/Collections?startIndex=1&limit=1", compatToken);
        using var hiddenNative = await native.GetAsync($"/api/v1/items/{hiddenFilm.Id}/collections", Cancel);
        using var hiddenCompat = await world.SendAsync(HttpMethod.Get, $"/Items/{hiddenFilm.Id:N}/Collections", compatToken);

        (filmNative ?? []).Select(collection => (collection.Id, collection.ItemCount)).Should().Equal((manual.Id, 2), (automatic.Id, 1));
        (episodeNative ?? []).Select(collection => collection.Id).Should().Equal(manual.Id);
        Items(filmCompat).Select(boxSet => (boxSet.GetProperty("Id").GetString(), boxSet.GetProperty("Type").GetString()))
            .Should().Equal((manual.Id.ToString("N"), "BoxSet"), (automatic.Id.ToString("N"), "BoxSet"));
        Names(episodeCompat).Should().Equal(manual.Name);
        Names(paged).Should().Equal(automatic.Name);
        paged.GetProperty("TotalRecordCount").GetInt32().Should().Be(2);
        paged.GetProperty("StartIndex").GetInt32().Should().Be(1);
        hiddenNative.StatusCode.Should().Be(HttpStatusCode.NotFound);
        hiddenCompat.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies creation and item changes through both APIs, including an atomic removal failure.</summary>
    [Fact]
    public async Task EditCollection_CompatWritesAppearInNativeAndAsABoxSet()
    {
        // Arrange
        await using var world = await CompatPlaybackTests.CompatWorld.StartAsync(_folder);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var local = world.Streams.LocalFilm.Id;
        var remote = world.Streams.RemoteFilm.Id;

        // Act
        using var created = await world.SendAsync(HttpMethod.Post, $"/Collections?name=Two%20Films&ids={local:N}", token);
        created.StatusCode.Should().Be(HttpStatusCode.OK);
        using var body = JsonDocument.Parse(await created.Content.ReadAsStringAsync(Cancel));
        var id = Guid.Parse(body.RootElement.GetProperty("Id").GetString()!);
        var compat = $"/Collections/{id:N}/Items";
        var native = $"/api/v1/collections/{id}";
        using var added = await world.SendAsync(HttpMethod.Post, $"{compat}?ids={remote:D},{local:N}", token);
        var populated = await world.Streams.Client.GetFromJsonAsync<CollectionDetailDto>(native, StratosJson.Options, Cancel);
        var boxSet = await GetAsync(world, $"/Items/{id:N}", token);
        using var partial = await world.SendAsync(HttpMethod.Delete, $"{compat}?ids={local:N},{Guid.NewGuid():N}", token);
        var retained = await world.Streams.Client.GetFromJsonAsync<CollectionDetailDto>(native, StratosJson.Options, Cancel);
        using var removed = await world.SendAsync(HttpMethod.Delete, $"{compat}?ids={remote:N},{local:N}", token);
        var emptied = await world.Streams.Client.GetFromJsonAsync<CollectionDetailDto>(native, StratosJson.Options, Cancel);
        var emptyBoxSet = await GetAsync(world, $"/Items/{id:N}", token);

        // Assert
        added.StatusCode.Should().Be(HttpStatusCode.NoContent);
        populated!.Collection.Name.Should().Be("Two Films");
        populated.Collection.Owner.Should().Be(CollectionOwner.Profile);
        populated.Items.Select(item => item.Id).Should().BeEquivalentTo([local, remote]);
        boxSet.GetProperty("Id").GetString().Should().Be(id.ToString("N"));
        boxSet.GetProperty("Type").GetString().Should().Be("BoxSet");
        boxSet.GetProperty("ChildCount").GetInt32().Should().Be(2);
        partial.StatusCode.Should().Be(HttpStatusCode.NotFound);
        retained!.Items.Select(item => item.Id).Should().BeEquivalentTo([local, remote]);
        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        emptied!.Items.Should().BeEmpty();
        emptyBoxSet.GetProperty("Type").GetString().Should().Be("BoxSet");
        emptyBoxSet.GetProperty("ChildCount").GetInt32().Should().Be(0);
    }

    /// <summary>Verifies native collection permissions and visibility apply to compatibility edits.</summary>
    [Fact]
    public async Task EditCollection_ViewerCannotModifyVisibleServerCollection()
    {
        // Arrange
        await using var world = await CompatPlaybackTests.CompatWorld.StartAsync(_folder);
        var guestNative = await world.Streams.GuestAsync();
        var guest = await world.TokenAsync(StreamWorld.GuestEmail, StreamWorld.GuestPassword);
        var local = world.Streams.LocalFilm.Id;
        using var seed = await world.Streams.Client.PostAsJsonAsync("/api/v1/collections",
            new CreateCollectionRequest("Server picks", CollectionOwner.Server, ItemIds: [local]), StratosJson.Options, Cancel);
        seed.StatusCode.Should().Be(HttpStatusCode.Created);
        var collection = (await seed.Content.ReadFromJsonAsync<CollectionDetailDto>(StratosJson.Options, Cancel))!.Collection;
        var edit = $"/Collections/{collection.Id:N}/Items?ids={local:N}";

        // Act
        using var hidden = await world.SendAsync(HttpMethod.Post, edit, guest);
        using var hiddenTitle = await world.SendAsync(HttpMethod.Post, $"/Collections?name=Hidden&ids={local:N}", guest);
        using var granted = await world.Streams.Client.PutAsJsonAsync($"/api/v1/accounts/{StreamWorld.Claim(guestNative, "sub")}/libraries",
            new SetLibraryAccessRequest(false, [world.Streams.LocalLibrary.Id]), StratosJson.Options, Cancel);
        var visible = await GetAsync(world, $"/Items/{collection.Id:N}", guest);
        using var forbiddenAdd = await world.SendAsync(HttpMethod.Post, edit, guest);
        using var forbiddenRemove = await world.SendAsync(HttpMethod.Delete, edit, guest);
        using var malformed = await world.SendAsync(HttpMethod.Post, "/Collections?name=Invalid&ids=not-a-guid", guest);
        using var anonymous = await world.SendAsync(HttpMethod.Post, "/Collections?name=Anonymous", null);

        // Assert
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        hiddenTitle.StatusCode.Should().Be(HttpStatusCode.NotFound);
        granted.StatusCode.Should().Be(HttpStatusCode.OK);
        visible.GetProperty("Type").GetString().Should().Be("BoxSet");
        forbiddenAdd.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        forbiddenRemove.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        malformed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private static string?[] Names(JsonElement answer) => [.. Items(answer).Select(item => item.GetProperty("Name").GetString())];

    private static JsonElement[] Items(JsonElement answer) =>
        [.. (answer.ValueKind == JsonValueKind.Array ? answer : answer.GetProperty("Items")).EnumerateArray()];

    private static string?[] CollectionTypes(JsonElement answer) =>
        [.. Items(answer).Select(view => view.TryGetProperty("CollectionType", out var type) ? type.GetString() : null)];

    private static async Task<JsonElement> GetAsync(CompatPlaybackTests.CompatWorld world, string url, string token)
    {
        using var response = await world.SendAsync(HttpMethod.Get, url, token);
        response.StatusCode.Should().Be(HttpStatusCode.OK, url);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));
        return document.RootElement.Clone();
    }

    // The local library (which has the film Alpha already) gets Gamma, Zeta (no collection) and Saga 1 to 3 (a server collection "Saga"); the guest sees no library.
    private static async Task<(Guid LibraryId, Guid CollectionId)> SeedAsync(CompatPlaybackTests.CompatWorld world)
    {
        var library = world.Streams.LocalLibrary;
        var items = world.Streams.Services.GetRequiredService<IMediaItemRepository>();
        var rootId = library.Roots[0].Id;
        var ids = new List<Guid>();
        foreach (var (title, year) in new[] { ("Saga 3", 2020), ("Saga 1", 2010), ("Saga 2", 2015), ("Zeta", 2001), ("Gamma", 2002) })
        {
            var item = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Movie, title, _now, year: year, rootId: rootId, path: title.Replace(' ', '_') + ".mkv").Value;
            (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
            ids.Add(item.Id);
        }

        using var created = await world.Streams.Client.PostAsJsonAsync(
            "/api/v1/collections", new CreateCollectionRequest("Saga", CollectionOwner.Server, ItemIds: [ids[0], ids[1], ids[2]]), StratosJson.Options, Cancel);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var collection = (await created.Content.ReadFromJsonAsync<CollectionDetailDto>(StratosJson.Options, Cancel))!.Collection.Id;
        return (library.Id, collection);
    }
}
