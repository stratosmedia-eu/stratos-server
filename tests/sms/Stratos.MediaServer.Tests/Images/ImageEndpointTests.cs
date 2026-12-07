// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Items;
using Stratos.Core.Items.Images;
using Stratos.Core.Scanning;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Items;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Images;

/// <summary>
/// Images end to end (VID-04, JFC-03.3): a real folder with posters and fanart is scanned through the Video plugin, and the
/// pictures are read from the native API and the Jellyfin-compatible port. Covers the BlurHash on every image, 304 on a
/// second request, resizing, the visibility filter (a hidden item is a 404), and the tag rule for requests without a token.
/// </summary>
public sealed class ImageEndpointTests : IDisposable
{
    private const string GuestEmail = "guest@example.test";
    private const string GuestPassword = "Plava-Kruska-2026!";
    private const string Header = "MediaBrowser Client=\"Jellyfin Android TV\", Device=\"Google TV\", DeviceId=\"tv-1\", Version=\"0.19.0\"";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-image-tests-{Guid.NewGuid():N}");

    /// <summary>Creates the library folder.</summary>
    public ImageEndpointTests() => Directory.CreateDirectory(_folder);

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
    /// Verifies the native API: the list carries a BlurHash and the size of every image, the picture is served unchanged with an ETag, a
    /// second request with that ETag answers 304, a resized copy is another entity that is also 304 the second time, WebP is chosen by
    /// the Accept header, and a type the item does not have is a 404.
    /// </summary>
    [Fact]
    public async Task NativeImages_PosterAndFanart_ListedServedResizedAndRevalidated()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);

        // Act
        var list = (await world.Native.GetFromJsonAsync<ImageInfoDto[]>($"/api/v1/items/{world.Film.Id}/images", StratosJson.Options, Cancel))!;
        using var original = await world.Native.GetAsync($"/api/v1/items/{world.Film.Id}/images/primary", Cancel);
        var etag = original.Headers.ETag!.Tag;
        using var again = await Send(world.Native, $"/api/v1/items/{world.Film.Id}/images/primary", etag);
        using var small = await world.Native.GetAsync($"/api/v1/items/{world.Film.Id}/images/primary?width=200", Cancel);
        using var smallAgain = await Send(world.Native, $"/api/v1/items/{world.Film.Id}/images/primary?width=200", small.Headers.ETag!.Tag);
        using var webP = await Send(world.Native, $"/api/v1/items/{world.Film.Id}/images/primary?width=200", null, accept: "image/webp");
        using var withTag = await world.Native.GetAsync($"/api/v1/items/{world.Film.Id}/images/primary?tag={list.Single(image => image.Type == ImageType.Primary).Url.Split("tag=")[1]}", Cancel);
        using var noLogo = await world.Native.GetAsync($"/api/v1/items/{world.Film.Id}/images/logo", Cancel);
        using var noType = await world.Native.GetAsync($"/api/v1/items/{world.Film.Id}/images/banner", Cancel);

        // Assert
        list.Select(image => image.Type).Should().BeEquivalentTo([ImageType.Primary, ImageType.Backdrop]);
        list.Should().OnlyContain(image => image.BlurHash.Length >= 6);
        list.Single(image => image.Type == ImageType.Primary).Should().Match<ImageInfoDto>(image => image.Width == 600 && image.Height == 900);
        original.StatusCode.Should().Be(HttpStatusCode.OK);
        original.Content.Headers.ContentType!.MediaType.Should().Be("image/jpeg");
        (await original.Content.ReadAsByteArrayAsync(Cancel)).Should().Equal(await File.ReadAllBytesAsync(Path.Combine(_folder, "films", "Film (2020)", "poster.jpg"), Cancel));
        original.Headers.CacheControl!.ToString().Should().Contain("must-revalidate");
        again.StatusCode.Should().Be(HttpStatusCode.NotModified);
        small.StatusCode.Should().Be(HttpStatusCode.OK);
        small.Headers.ETag!.Tag.Should().NotBe(etag);
        SkiaImageProcessorTests.SizeOf(await small.Content.ReadAsByteArrayAsync(Cancel)).Should().Be((200, 300));
        smallAgain.StatusCode.Should().Be(HttpStatusCode.NotModified);
        webP.Content.Headers.ContentType!.MediaType.Should().Be("image/webp");
        withTag.Headers.CacheControl!.ToString().Should().Contain("immutable");
        noLogo.StatusCode.Should().Be(HttpStatusCode.NotFound);
        noType.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies that a profile without access to the library gets a 404 for the list and the picture, like for an item that does not exist.</summary>
    [Fact]
    public async Task NativeImages_HiddenItem_IsNotFoundLikeAMissingOne()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        using var guest = await world.GuestNativeAsync();

        // Act
        using var hiddenList = await guest.GetAsync($"/api/v1/items/{world.Film.Id}/images", Cancel);
        using var hidden = await guest.GetAsync($"/api/v1/items/{world.Film.Id}/images/primary", Cancel);
        using var missing = await guest.GetAsync($"/api/v1/items/{Guid.CreateVersion7()}/images/primary", Cancel);
        using var anonymous = await new HttpClient { BaseAddress = world.Native.BaseAddress }.GetAsync($"/api/v1/items/{world.Film.Id}/images/primary", Cancel);

        // Assert
        hiddenList.StatusCode.Should().Be(HttpStatusCode.NotFound);
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Verifies that a series, its season and an episode get their artwork from the folders above the episode's file: the series
    /// poster from the series folder, the episode still from <c>&lt;file&gt;-thumb.jpg</c>.
    /// </summary>
    [Fact]
    public async Task NativeImages_SeriesSeasonAndEpisode_GetTheirOwnArtwork()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);

        // Act
        var series = await world.Native.GetFromJsonAsync<ImageInfoDto[]>($"/api/v1/items/{world.Series.Id}/images", StratosJson.Options, Cancel);
        var season = await world.Native.GetFromJsonAsync<ImageInfoDto[]>($"/api/v1/items/{world.Season.Id}/images", StratosJson.Options, Cancel);
        var episode = await world.Native.GetFromJsonAsync<ImageInfoDto[]>($"/api/v1/items/{world.Episode.Id}/images", StratosJson.Options, Cancel);

        // Assert
        series!.Select(image => image.Type).Should().BeEquivalentTo([ImageType.Primary, ImageType.Backdrop]);
        season.Should().BeEmpty("the show has no poster for season 1");
        episode!.Select(image => (image.Type, image.Width, image.Height)).Should().Equal((ImageType.Thumb, 640, 360));
    }

    /// <summary>
    /// Verifies BRD-11.2: the season without artwork lists the brand placeholder (flagged, with its size and BlurHash) in its
    /// item details, its primary picture is served from the placeholder at the asked size and format, the film with a poster
    /// lists no placeholder, and the list of the season's own images stays empty.
    /// </summary>
    [Fact]
    public async Task NativeImages_ItemWithoutArtwork_GetsTheBrandPlaceholder()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);

        // Act
        var season = (await world.Native.GetFromJsonAsync<MediaItemDetailDto>($"/api/v1/items/{world.Season.Id}", StratosJson.Options, Cancel))!;
        var film = (await world.Native.GetFromJsonAsync<MediaItemDetailDto>($"/api/v1/items/{world.Film.Id}", StratosJson.Options, Cancel))!;
        var own = await world.Native.GetFromJsonAsync<ImageInfoDto[]>($"/api/v1/items/{world.Season.Id}/images", StratosJson.Options, Cancel);
        var placeholder = season.Images.Single();
        using var picture = await world.Native.GetAsync(placeholder.Url, Cancel);
        using var small = await Send(world.Native, $"/api/v1/items/{world.Season.Id}/images/primary?width=200", null, accept: "image/webp");
        using var again = await Send(world.Native, $"/api/v1/items/{world.Season.Id}/images/primary?width=200", small.Headers.ETag!.Tag, accept: "image/webp");
        using var backdrop = await world.Native.GetAsync($"/api/v1/items/{world.Season.Id}/images/backdrop", Cancel);

        // Assert
        placeholder.Should().Match<ImageInfoDto>(image => image.Placeholder == true && image.Type == ImageType.Primary && image.Width == 1000 && image.Height == 1500);
        placeholder.Url.Should().EndWith("?tag=ph3-season");
        placeholder.BlurHash.Should().Be(ItemPlaceholders.Describe("season")!.BlurHash);
        film.Images.Should().OnlyContain(image => image.Placeholder == null);
        own.Should().BeEmpty();
        picture.StatusCode.Should().Be(HttpStatusCode.OK);
        picture.Content.Headers.ContentType!.MediaType.Should().Be("image/png");
        picture.Headers.CacheControl!.ToString().Should().Contain("immutable");
        SkiaImageProcessorTests.SizeOf(await picture.Content.ReadAsByteArrayAsync(Cancel)).Should().Be((1000, 1500));
        small.Content.Headers.ContentType!.MediaType.Should().Be("image/webp");
        SkiaImageProcessorTests.SizeOf(await small.Content.ReadAsByteArrayAsync(Cancel)).Should().Be((200, 300));
        again.StatusCode.Should().Be(HttpStatusCode.NotModified);
        backdrop.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// Verifies the compat port: item lists carry image tags, BlurHashes, the aspect ratio and the series' tags, the picture is served with a
    /// token, resized by maxWidth and fill parameters, a second request is 304, HEAD works, and an episode's Primary is its still.
    /// </summary>
    [Fact]
    public async Task CompatImages_BrowsedItems_HaveTagsAndServeResizedPictures()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        var token = await world.CompatTokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        // Act
        var films = await world.CompatJsonAsync($"/Items?ParentId={world.LibraryId:N}&IncludeItemTypes=Movie&Recursive=true&Fields=PrimaryImageAspectRatio", token);
        var film = films.GetProperty("Items").EnumerateArray().Single();
        var primaryTag = film.GetProperty("ImageTags").GetProperty("Primary").GetString()!;
        var backdropTag = film.GetProperty("BackdropImageTags")[0].GetString()!;
        var episodes = await world.CompatJsonAsync($"/Shows/{world.Series.Id:N}/Episodes", token);
        var episode = episodes.GetProperty("Items").EnumerateArray().Single();
        using var picture = await world.CompatGetAsync($"/Items/{world.Film.Id:N}/Images/Primary?tag={primaryTag}&maxWidth=300&quality=70", token);
        using var again = await world.CompatGetAsync($"/Items/{world.Film.Id:N}/Images/Primary?tag={primaryTag}&maxWidth=300&quality=70", token, ifNoneMatch: picture.Headers.ETag!.Tag);
        using var fill = await world.CompatGetAsync($"/Items/{world.Film.Id:N}/Images/Backdrop/0?fillWidth=400&fillHeight=400", token);
        using var secondBackdrop = await world.CompatGetAsync($"/Items/{world.Film.Id:N}/Images/Backdrop/1", token);
        using var head = new HttpRequestMessage(HttpMethod.Head, $"/Items/{world.Film.Id:N}/Images/Primary");
        head.Headers.Add("X-Emby-Token", token);
        using var headAnswer = await world.Compat.SendAsync(head, Cancel);
        using var still = await world.CompatGetAsync($"/Items/{world.Episode.Id:N}/Images/Primary", token);

        // Assert
        film.GetProperty("PrimaryImageAspectRatio").GetDouble().Should().BeApproximately(600d / 900, 0.0001);
        film.GetProperty("ImageBlurHashes").GetProperty("Primary").GetProperty(primaryTag).GetString().Should().NotBeNullOrEmpty();
        film.GetProperty("ImageBlurHashes").GetProperty("Backdrop").GetProperty(backdropTag).GetString().Should().NotBeNullOrEmpty();
        episode.GetProperty("ImageTags").GetProperty("Primary").GetString().Should().NotBeNullOrEmpty("a still is an episode's Primary");
        episode.GetProperty("SeriesPrimaryImageTag").GetString().Should().NotBeNullOrEmpty();
        episode.GetProperty("ParentBackdropItemId").GetString().Should().Be(world.Series.Id.ToString("N"));
        picture.StatusCode.Should().Be(HttpStatusCode.OK);
        SkiaImageProcessorTests.SizeOf(await picture.Content.ReadAsByteArrayAsync(Cancel)).Should().Be((300, 450));
        again.StatusCode.Should().Be(HttpStatusCode.NotModified);
        SkiaImageProcessorTests.SizeOf(await fill.Content.ReadAsByteArrayAsync(Cancel)).Should().Be((400, 400));
        secondBackdrop.StatusCode.Should().Be(HttpStatusCode.NotFound);
        headAnswer.StatusCode.Should().Be(HttpStatusCode.OK);
        headAnswer.Headers.ETag.Should().NotBeNull();
        SkiaImageProcessorTests.SizeOf(await still.Content.ReadAsByteArrayAsync(Cancel)).Should().Be((640, 360));
    }

    /// <summary>
    /// Verifies the sign-in rule: without a token only the item's current tag opens the picture (a plain image URL works), and no tag, a wrong
    /// tag, or a token of a profile that may not see the item answers 404.
    /// </summary>
    [Fact]
    public async Task CompatImages_WithoutToken_NeedsTheCurrentTagAndHiddenItemsAreNotFound()
    {
        // Arrange (ImagesByIdEnabled off: today's behaviour, CAPI-10)
        await using var world = await World.StartAsync(_folder, imagesById: false);
        var admin = await world.CompatTokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var film = (await world.CompatJsonAsync($"/Items/{world.Film.Id:N}", admin));
        var tag = film.GetProperty("ImageTags").GetProperty("Primary").GetString()!;
        await world.CreateGuestAsync();
        var guest = await world.CompatTokenAsync(GuestEmail, GuestPassword);

        // Act
        using var withTag = await world.CompatGetAsync($"/Items/{world.Film.Id:N}/Images/Primary?tag={tag}", null);
        using var noTag = await world.CompatGetAsync($"/Items/{world.Film.Id:N}/Images/Primary", null);
        using var wrongTag = await world.CompatGetAsync($"/Items/{world.Film.Id:N}/Images/Primary?tag=00000000000000000000000000000000", null);
        using var expiredToken = await world.CompatGetAsync($"/Items/{world.Film.Id:N}/Images/Primary", "not-a-token");
        using var hiddenForGuest = await world.CompatGetAsync($"/Items/{world.Film.Id:N}/Images/Primary?tag={tag}", guest);
        using var unknownItem = await world.CompatGetAsync($"/Items/{Guid.CreateVersion7():N}/Images/Primary?tag={tag}", null);
        using var otherType = await world.CompatGetAsync($"/Items/{world.Film.Id:N}/Images/Disc?tag={tag}", null);

        // Assert
        withTag.StatusCode.Should().Be(HttpStatusCode.OK);
        withTag.Headers.CacheControl!.ToString().Should().Contain("immutable");
        new[] { noTag, wrongTag, expiredToken, hiddenForGuest, unknownItem, otherType }.Select(response => response.StatusCode)
            .Should().OnlyContain(status => status == HttpStatusCode.NotFound);
    }

    /// <summary>
    /// Verifies CAPI-10 (switch on, the default): without a token and without a tag a film's picture is served by identifier alone, the tag
    /// path keeps working, a wrong tag stays a 404, an unknown identifier and a type the item lacks are plain 404s.
    /// </summary>
    [Fact]
    public async Task CompatImages_ImagesByIdOn_ServedWithoutTagAndHiddenOrUnknownAreNotFound()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        var admin = await world.CompatTokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var tag = (await world.CompatJsonAsync($"/Items/{world.Film.Id:N}", admin)).GetProperty("ImageTags").GetProperty("Primary").GetString()!;

        // Act
        using var byId = await world.CompatGetAsync($"/Items/{world.Film.Id:N}/Images/Primary?maxWidth=200", null);
        using var backdrop = await world.CompatGetAsync($"/Items/{world.Film.Id:N}/Images/Backdrop/0", null);
        using var withTag = await world.CompatGetAsync($"/Items/{world.Film.Id:N}/Images/Primary?tag={tag}", null);
        using var wrongTag = await world.CompatGetAsync($"/Items/{world.Film.Id:N}/Images/Primary?tag=00000000000000000000000000000000", null);
        using var unknownItem = await world.CompatGetAsync($"/Items/{Guid.CreateVersion7():N}/Images/Primary", null);
        using var noLogo = await world.CompatGetAsync($"/Items/{world.Film.Id:N}/Images/Logo", null);

        // Assert
        byId.StatusCode.Should().Be(HttpStatusCode.OK);
        backdrop.StatusCode.Should().Be(HttpStatusCode.OK);
        withTag.StatusCode.Should().Be(HttpStatusCode.OK);
        new[] { wrongTag, unknownItem, noLogo }.Select(response => response.StatusCode)
            .Should().OnlyContain(status => status == HttpStatusCode.NotFound);
    }

    /// <summary>
    /// Verifies CAPI-10's account rule: once a guest account is limited to chosen libraries (it has none), the film's library is no longer
    /// one every account sees, so the tagless request is a 404 (also with a token of the guest), while the tag path keeps working.
    /// </summary>
    [Fact]
    public async Task CompatImages_ImagesByIdOn_LibraryLimitedToSomeAccounts_NeedsTheTag()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        var admin = await world.CompatTokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var tag = (await world.CompatJsonAsync($"/Items/{world.Film.Id:N}", admin)).GetProperty("ImageTags").GetProperty("Primary").GetString()!;
        await world.CreateGuestAsync();
        var guest = await world.CompatTokenAsync(GuestEmail, GuestPassword);

        // Act
        using var byId = await world.CompatGetAsync($"/Items/{world.Film.Id:N}/Images/Primary", null);
        using var withTag = await world.CompatGetAsync($"/Items/{world.Film.Id:N}/Images/Primary?tag={tag}", null);
        using var hiddenForGuest = await world.CompatGetAsync($"/Items/{world.Film.Id:N}/Images/Primary", guest);

        // Assert
        byId.StatusCode.Should().Be(HttpStatusCode.NotFound);
        hiddenForGuest.StatusCode.Should().Be(HttpStatusCode.NotFound);
        withTag.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// Verifies BRD-11.3: on the compat port the season without artwork has the placeholder's tag as its Primary, the picture is
    /// served with a token and without one (the tag names the picture, so an unknown identifier gets the very same answer and shows
    /// nothing), an unknown placeholder tag is a 404, and the film keeps its own tag.
    /// </summary>
    [Fact]
    public async Task CompatImages_ItemWithoutArtwork_GetsTheBrandPlaceholder()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        var token = await world.CompatTokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        // Act
        var season = await world.CompatJsonAsync($"/Items/{world.Season.Id:N}", token);
        var film = await world.CompatJsonAsync($"/Items/{world.Film.Id:N}", token);
        var tag = season.GetProperty("ImageTags").GetProperty("Primary").GetString()!;
        using var signedIn = await world.CompatGetAsync($"/Items/{world.Season.Id:N}/Images/Primary?maxWidth=300", token);
        using var anonymous = await world.CompatGetAsync($"/Items/{world.Season.Id:N}/Images/Primary?tag={tag}&maxWidth=300", null);
        using var unknownItem = await world.CompatGetAsync($"/Items/{Guid.CreateVersion7():N}/Images/Primary?tag={tag}&maxWidth=300", null);
        using var unknownPicture = await world.CompatGetAsync($"/Items/{world.Season.Id:N}/Images/Primary?tag=ph3-nothing", null);

        // Assert
        tag.Should().Be("ph3-season");
        film.GetProperty("ImageTags").GetProperty("Primary").GetString().Should().NotStartWith(ItemPlaceholders.TagPrefix);
        signedIn.StatusCode.Should().Be(HttpStatusCode.OK);
        SkiaImageProcessorTests.SizeOf(await signedIn.Content.ReadAsByteArrayAsync(Cancel)).Should().Be((300, 450));
        anonymous.StatusCode.Should().Be(HttpStatusCode.OK);
        anonymous.Headers.CacheControl!.ToString().Should().Contain("immutable");
        (await unknownItem.Content.ReadAsByteArrayAsync(Cancel)).Should().Equal(await anonymous.Content.ReadAsByteArrayAsync(Cancel));
        unknownPicture.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, string url, string? ifNoneMatch, string? accept = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (ifNoneMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-None-Match", ifNoneMatch);
        }

        if (accept is not null)
        {
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
        }

        return await client.SendAsync(request, Cancel);
    }

    // A started host with a scanned library: Film (poster + fanart), Show (poster + fanart, one episode with a still).
    private sealed class World : IAsyncDisposable
    {
        private readonly TestHost _host;
        private readonly RunningHost _running;

        private World(TestHost host, RunningHost running, HttpClient compat)
        {
            _host = host;
            _running = running;
            Compat = compat;
        }

        public HttpClient Native => _running.Client;

        public HttpClient Compat { get; }

        public Guid LibraryId { get; private set; }

        public MediaItem Film { get; private set; } = null!;

        public MediaItem Series { get; private set; } = null!;

        public MediaItem Season { get; private set; } = null!;

        public MediaItem Episode { get; private set; } = null!;

        public static async Task<World> StartAsync(string folder, bool imagesById = true)
        {
            string[] files =
            [
                "films/Film (2020)/Film (2020).mkv",
                "series/Show (2019)/Season 1/Show S01E01.mkv",
            ];
            foreach (var file in files)
            {
                var target = Path.Combine(folder, file);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                await File.WriteAllBytesAsync(target, [0, 1, 2, 3], Cancel);
            }

            await File.WriteAllBytesAsync(Path.Combine(folder, "films", "Film (2020)", "poster.jpg"), SkiaImageProcessorTests.Picture(600, 900), Cancel);
            await File.WriteAllBytesAsync(Path.Combine(folder, "films", "Film (2020)", "fanart.jpg"), SkiaImageProcessorTests.Picture(1600, 900), Cancel);
            await File.WriteAllBytesAsync(Path.Combine(folder, "series", "Show (2019)", "poster.jpg"), SkiaImageProcessorTests.Picture(600, 900), Cancel);
            await File.WriteAllBytesAsync(Path.Combine(folder, "series", "Show (2019)", "fanart.jpg"), SkiaImageProcessorTests.Picture(1600, 900), Cancel);
            await File.WriteAllBytesAsync(Path.Combine(folder, "series", "Show (2019)", "Season 1", "Show S01E01-thumb.jpg"), SkiaImageProcessorTests.Picture(640, 360), Cancel);

            var port = GetFreePort();
            var host = TestHost.Create([$"--urls=http://127.0.0.1:0;http://127.0.0.1:{port}", $"--Plugins:jellyfin_compat:HttpPort={port}", $"--Plugins:jellyfin_compat:ImagesByIdEnabled={imagesById}"]);
            var running = await host.StartAsync(cancellationToken: Cancel);
            var world = new World(host, running, new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") });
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
            await using var scope = running.App.Services.CreateAsyncScope();
            var scanner = scope.ServiceProvider.GetRequiredService<LibraryScanService>();
            (await scanner.ScanAsync(new ScanRequest(library.Id), Cancel)).IsSuccess.Should().BeTrue();
            (await scanner.ScanAsync(new ScanRequest(seriesLibrary.Id), Cancel)).IsSuccess.Should().BeTrue();

            var items = scope.ServiceProvider.GetRequiredService<IMediaItemRepository>();
            async Task<IReadOnlyList<MediaItemSummaryDto>> TopOfAsync(Guid id) => (await running.Client.GetFromJsonAsync<Stratos.Sdk.Paging.PagedResult<MediaItemSummaryDto>>(
                $"/api/v1/libraries/{id}/items?pageSize=100", StratosJson.Options, Cancel))!.Items;
            world.Film = (await items.GetByIdAsync((await TopOfAsync(library.Id)).Single(item => item.Kind == ItemKind.Movie).Id, Cancel))!;
            world.Series = (await items.GetByIdAsync((await TopOfAsync(seriesLibrary.Id)).Single(item => item.Kind == ItemKind.Series).Id, Cancel))!;
            world.Season = (await items.GetChildrenAsync(world.Series.Id, Cancel)).Single();
            world.Episode = (await items.GetChildrenAsync(world.Season.Id, Cancel)).Single();
            return world;
        }

        public async Task CreateGuestAsync()
        {
            await using var scope = _running.App.Services.CreateAsyncScope();
            var created = await scope.ServiceProvider.GetRequiredService<CreateAccountHandler>().HandleAsync(new CreateAccountRequest(GuestEmail, GuestPassword, "Gost"), Cancel);
            created.IsSuccess.Should().BeTrue();
        }

        public async Task<HttpClient> GuestNativeAsync()
        {
            await CreateGuestAsync();
            var guest = new HttpClient { BaseAddress = Native.BaseAddress };
            var login = new SignInRequest(GuestEmail, GuestPassword, new DeviceInfoDto(Guid.CreateVersion7(), "Phone", "SMP", "1.0"));
            using var response = await guest.PostAsJsonAsync("/api/v1/auth/sign-in", login, StratosJson.Options, Cancel);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var tokens = (await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
            guest.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
            return guest;
        }

        public async Task<string> CompatTokenAsync(string userName, string password)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/Users/AuthenticateByName")
            {
                Content = new StringContent(JsonSerializer.Serialize(new { Username = userName, Pw = password }), Encoding.UTF8, "application/json"),
            };
            request.Headers.TryAddWithoutValidation("Authorization", Header);
            using var response = await Compat.SendAsync(request, Cancel);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));
            return document.RootElement.GetProperty("AccessToken").GetString()!;
        }

        public Task<HttpResponseMessage> CompatGetAsync(string url, string? token, string? ifNoneMatch = null)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (token is not null)
            {
                request.Headers.Add("X-Emby-Token", token);
            }

            if (ifNoneMatch is not null)
            {
                request.Headers.TryAddWithoutValidation("If-None-Match", ifNoneMatch);
            }

            return Compat.SendAsync(request, Cancel);
        }

        public async Task<JsonElement> CompatJsonAsync(string url, string token)
        {
            using var response = await CompatGetAsync(url, token);
            response.StatusCode.Should().Be(HttpStatusCode.OK, url);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));
            return document.RootElement.Clone();
        }

        public async ValueTask DisposeAsync()
        {
            Compat.Dispose();
            await _running.DisposeAsync();
            _host.Dispose();
        }

        private static int GetFreePort()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
    }
}
