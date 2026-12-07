// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>
/// The small routes of the Jellyfin-compatible port that the apps ask for beyond browsing (JFC-03c), with the real host:
/// the shapes of Jellyfin's DTOs, 404 for unknown and hidden items, and what a signed-in app may see of others.
/// </summary>
public sealed class CompatExtrasTests
{
    private const string GuestEmail = "guest@example.test";
    private const string GuestPassword = "Plava-Kruska-2026!";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies the empty answers for a visible item: a QueryResult, or a bare array where Jellyfin returns one, and the theme result with its owner.</summary>
    [Fact]
    public async Task ItemExtras_VisibleItem_ReturnEmptyAnswersInJellyfinsShapes()
    {
        // Arrange
        await using var host = await CompatBrowseTests.CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var id = host.Heat.Id.ToString("N");
        var me = host.AdminProfileId.ToString("N");

        // Act
        var pages = new[]
        {
            await host.GetJsonAsync($"/Items/{id}/Similar?userId={me}&limit=12&fields=PrimaryImageAspectRatio", token),
            await host.GetJsonAsync($"/Shows/{host.Show.Id:N}/Similar", token),
            await host.GetJsonAsync($"/Movies/{id}/Similar", token),
            await host.GetJsonAsync($"/Items/{id}/Intros", token),
            await host.GetJsonAsync($"/Users/{me}/Items/{id}/Intros", token),
            await host.GetJsonAsync($"/MediaSegments/{id}", token),
            await host.GetJsonAsync("/Persons?limit=24", token),
            await host.GetJsonAsync("/Artists", token),
            await host.GetJsonAsync("/LiveTv/Channels?userId=" + me, token),
            await host.GetJsonAsync("/LiveTv/Programs?limit=10", token),
        };
        var features = await host.GetJsonAsync($"/Items/{id}/SpecialFeatures", token);
        var featuresViaUser = await host.GetJsonAsync($"/Users/{me}/Items/{id}/SpecialFeatures", token);
        var trailers = await host.GetJsonAsync($"/Items/{id}/LocalTrailers", token);
        var trailersViaUser = await host.GetJsonAsync($"/Users/{me}/Items/{id}/LocalTrailers", token);
        var themes = await host.GetJsonAsync($"/Items/{id}/ThemeMedia?userId={me}&inheritFromParent=true", token);
        var viewThemes = await host.GetJsonAsync($"/Items/{host.Films.Id:N}/ThemeMedia", token);

        // Assert
        foreach (var page in pages)
        {
            page.GetProperty("Items").GetArrayLength().Should().Be(0);
            page.GetProperty("TotalRecordCount").GetInt32().Should().Be(0);
            page.GetProperty("StartIndex").GetInt32().Should().Be(0);
        }

        trailers.ValueKind.Should().Be(JsonValueKind.Array);
        trailers.GetArrayLength().Should().Be(0);
        trailersViaUser.GetArrayLength().Should().Be(0);
        features.ValueKind.Should().Be(JsonValueKind.Array);
        features.GetArrayLength().Should().Be(0);
        featuresViaUser.GetRawText().Should().Be("[]");
        foreach (var name in new[] { "ThemeVideosResult", "ThemeSongsResult", "SoundtrackSongsResult" })
        {
            themes.GetProperty(name).GetProperty("Items").GetArrayLength().Should().Be(0);
            themes.GetProperty(name).GetProperty("TotalRecordCount").GetInt32().Should().Be(0);
        }

        themes.GetProperty("ThemeSongsResult").GetProperty("OwnerId").GetString().Should().Be(id);
        viewThemes.GetProperty("ThemeVideosResult").GetProperty("OwnerId").GetString().Should().Be(host.Films.Id.ToString("N"));
    }

    /// <summary>Verifies that every per-item route answers 404 for an unknown item, for an item of a library the profile may not see, and for another user's id.</summary>
    [Fact]
    public async Task ItemExtras_UnknownHiddenOrOtherUser_AreNotFound()
    {
        // Arrange
        await using var host = await CompatBrowseTests.CompatHost.StartAsync();
        var guestProfile = await host.CreateGuestAsync();
        var guest = await host.TokenAsync(GuestEmail, GuestPassword);
        var admin = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var unknown = Guid.CreateVersion7().ToString("N");
        var hidden = host.Heat.Id.ToString("N");
        string[] Paths(string id, string user) =>
        [
            $"/Items/{id}/ThemeMedia", $"/Items/{id}/Intros", $"/Items/{id}/SpecialFeatures", $"/Items/{id}/LocalTrailers", $"/Items/{id}/Similar", $"/Shows/{id}/Similar",
            $"/Movies/{id}/Similar", $"/MediaSegments/{id}", $"/Items/{id}/Ancestors", $"/Users/{user}/Items/{id}/Intros", $"/Users/{user}/Items/{id}/SpecialFeatures", $"/Users/{user}/Items/{id}/LocalTrailers",
        ];

        // Act
        var results = new List<(string Url, HttpStatusCode Status)>();
        foreach (var url in Paths(unknown, host.AdminProfileId.ToString("N")))
        {
            using var response = await host.GetAsync(url, admin);
            results.Add((url, response.StatusCode));
        }

        foreach (var url in Paths(hidden, guestProfile.ToString("N")))
        {
            using var response = await host.GetAsync(url, guest);
            results.Add((url, response.StatusCode));
        }

        foreach (var url in Paths(hidden, Guid.CreateVersion7().ToString("N")).Where(path => path.StartsWith("/Users/", StringComparison.Ordinal)))
        {
            using var response = await host.GetAsync(url, admin);
            results.Add((url, response.StatusCode));
        }

        // Assert
        results.Should().OnlyContain(result => result.Status == HttpStatusCode.NotFound);
    }

    /// <summary>Verifies the exact order and response shapes for an episode, season, film and library on both APIs.</summary>
    [Fact]
    public async Task Ancestors_VideoTargets_ReturnOrderedSummariesOnBothApis()
    {
        await using var host = await CompatBrowseTests.CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        foreach (var (id, ids, kinds, types) in new (Guid, Guid[], string?[], string[])[]
        {
            (host.EpisodeS1E1.Id, [host.Season1.Id, host.Show.Id, host.Series.Id], ["season", "series", null], ["Season", "Series", "CollectionFolder"]),
            (host.Season1.Id, [host.Show.Id, host.Series.Id], ["series", null], ["Series", "CollectionFolder"]),
            (host.Heat.Id, [host.Films.Id], [null], ["CollectionFolder"]),
            (host.Films.Id, [], [], []),
        })
        {
            var native = await host.Running.Client.GetFromJsonAsync<JsonElement>($"/api/v1/items/{id}/ancestors", Cancel);
            var compat = await host.GetJsonAsync($"/Items/{id:N}/Ancestors?userId={host.AdminProfileId:N}", token);
            native.EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).Should().Equal(ids);
            native.EnumerateArray().Select(item => item.TryGetProperty("kind", out var kind) ? kind.GetString() : null).Should().Equal(kinds);
            compat.EnumerateArray().Select(item => item.GetProperty("Id").GetString()).Should().Equal(ids.Select(ancestor => ancestor.ToString("N")));
            compat.EnumerateArray().Select(item => item.GetProperty("Type").GetString()).Should().Equal(types);
        }
    }

    /// <summary>Verifies that a music track returns its album and music library on both APIs.</summary>
    [Fact]
    public async Task Ancestors_Track_ReturnsAlbumAndMusicLibrary()
    {
        await using var host = await CompatBrowseTests.CompatHost.StartAsync();
        await using var scope = host.Running.App.Services.CreateAsyncScope();
        var added = new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero);
        var root = LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Local, "/media/test-music").Value;
        var library = Library.Create(Guid.CreateVersion7(), "Music library", MediaType.Music, [root], "stratos.plugin.music", added).Value;
        (await scope.ServiceProvider.GetRequiredService<ILibraryRepository>().AddAsync(library, Cancel)).IsSuccess.Should().BeTrue();
        var items = scope.ServiceProvider.GetRequiredService<IMediaItemRepository>();
        var album = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Album, "Test album", added).Value;
        var track = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Track, "Test track", added, album.Id).Value;
        (await items.AddAsync(album, Cancel)).IsSuccess.Should().BeTrue();
        (await items.AddAsync(track, Cancel)).IsSuccess.Should().BeTrue();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        var native = await host.Running.Client.GetFromJsonAsync<JsonElement>($"/api/v1/items/{track.Id}/ancestors", Cancel);
        var compat = await host.GetJsonAsync($"/Items/{track.Id:N}/Ancestors", token);

        native.EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).Should().Equal(album.Id, library.Id);
        native.EnumerateArray().Select(item => item.GetProperty("title").GetString()).Should().Equal(album.Title, library.Name);
        native.EnumerateArray().Select(item => item.GetProperty("mediaType").GetString()).Should().Equal("music", "music");
        native[0].GetProperty("kind").GetString().Should().Be("album");
        native[1].TryGetProperty("kind", out _).Should().BeFalse();
        compat.EnumerateArray().Select(item => item.GetProperty("Id").GetString()).Should().Equal(album.Id.ToString("N"), library.Id.ToString("N"));
        compat[0].GetProperty("Type").GetString().Should().Be("MusicAlbum");
        compat[0].GetProperty("IsFolder").GetBoolean().Should().BeTrue();
        compat[1].GetProperty("Type").GetString().Should().Be("CollectionFolder");
        compat[1].GetProperty("CollectionType").GetString().Should().Be("music");
    }

    /// <summary>Verifies that a signed-in profile cannot use either route to name a hidden library or learn whether it exists.</summary>
    [Fact]
    public async Task Ancestors_HiddenOrUnknownTarget_ReturnsNotFoundOnBothApis()
    {
        await using var host = await CompatBrowseTests.CompatHost.StartAsync();
        await host.CreateGuestAsync();
        await host.GrantAsync(host.Series);
        var compatToken = await host.TokenAsync(GuestEmail, GuestPassword);
        var signIn = new SignInRequest(GuestEmail, GuestPassword, new DeviceInfoDto(Guid.CreateVersion7(), "Test", "Stratos tests", "1.0"));
        using var signedIn = await host.Running.Client.PostAsJsonAsync("/api/v1/auth/sign-in", signIn, StratosJson.Options, Cancel);
        signedIn.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokens = await signedIn.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel);
        tokens.Should().NotBeNull();
        var bearer = new AuthenticationHeaderValue("Bearer", tokens?.AccessToken);

        using var allowed = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/items/{host.EpisodeS1E1.Id}/ancestors");
        allowed.Headers.Authorization = bearer;
        using var visible = await host.Running.Client.SendAsync(allowed, Cancel);
        visible.StatusCode.Should().Be(HttpStatusCode.OK);

        foreach (var id in new[] { host.Heat.Id, host.Films.Id, Guid.CreateVersion7() })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/items/{id}/ancestors");
            request.Headers.Authorization = bearer;
            using var native = await host.Running.Client.SendAsync(request, Cancel);
            using var compat = await host.GetAsync($"/Items/{id:N}/Ancestors", compatToken);
            native.StatusCode.Should().Be(HttpStatusCode.NotFound);
            compat.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await native.Content.ReadAsStringAsync(Cancel)).Should().NotContain(host.Films.Name);
            (await compat.Content.ReadAsStringAsync(Cancel)).Should().NotContain(host.Films.Name);
        }
    }

    /// <summary>Verifies the client log is accepted with a body that holds a token: the answer has a FileName (the route never reads the body, so it cannot store or log it).</summary>
    [Fact]
    public async Task ClientLog_DocumentWithATokenInIt_IsAccepted()
    {
        // Arrange
        await using var host = await CompatBrowseTests.CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        const string secret = "client-log-secret-4711";
        using var request = new HttpRequestMessage(HttpMethod.Post, "/ClientLog/Document")
        {
            Content = new StringContent("ApiKey=" + secret + " at 12:00 something happened", Encoding.UTF8, "text/plain"),
        };
        request.Headers.Add("X-Emby-Token", token);

        // Act
        using var response = await host.Compat.SendAsync(request, Cancel);
        using var anonymous = await host.SendAsync(HttpMethod.Post, "/ClientLog/Document", null, "x");
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement;

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.GetProperty("FileName").GetString().Should().BeEmpty();
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies the static localization lists have Jellyfin's fields, and need a token.</summary>
    [Fact]
    public async Task Localization_Lists_HaveJellyfinsShapes()
    {
        // Arrange
        await using var host = await CompatBrowseTests.CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        // Act
        var cultures = await host.GetJsonAsync("/Localization/Cultures", token);
        var countries = await host.GetJsonAsync("/Localization/Countries", token);
        var ratings = await host.GetJsonAsync("/Localization/ParentalRatings", token);
        var options = await host.GetJsonAsync("/Localization/Options", token);
        using var anonymous = await host.GetAsync("/Localization/Cultures", null);

        // Assert
        var english = cultures.EnumerateArray().Single(culture => culture.GetProperty("TwoLetterISOLanguageName").GetString() == "en");
        english.GetProperty("Name").GetString().Should().NotBeNullOrEmpty();
        english.GetProperty("DisplayName").GetString().Should().NotBeNullOrEmpty();
        english.GetProperty("ThreeLetterISOLanguageName").GetString().Should().Be("eng");
        english.GetProperty("ThreeLetterISOLanguageNames")[0].GetString().Should().Be("eng");
        var us = countries.EnumerateArray().Single(country => country.GetProperty("TwoLetterISORegionName").GetString() == "US");
        us.GetProperty("ThreeLetterISORegionName").GetString().Should().Be("USA");
        us.GetProperty("DisplayName").GetString().Should().NotBeNullOrEmpty();
        var pg13 = ratings.EnumerateArray().Single(rating => rating.GetProperty("Name").GetString() == "PG-13");
        pg13.GetProperty("Value").GetInt32().Should().Be(7);
        pg13.GetProperty("RatingScore").GetProperty("score").GetInt32().Should().Be(7);
        options.EnumerateArray().Should().Contain(option => option.GetProperty("Value").GetString() == "en-US" && option.GetProperty("Name").GetString()!.Length > 0);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies the endpoint information comes from the connection (loopback in the test), and needs a token; a forged header changes nothing.</summary>
    [Fact]
    public async Task SystemEndpoint_LoopbackConnection_IsLocalAndInNetwork()
    {
        // Arrange
        await using var host = await CompatBrowseTests.CompatHost.StartAsync();
        var token = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        using var forged = new HttpRequestMessage(HttpMethod.Get, "/System/Endpoint");
        forged.Headers.Add("X-Emby-Token", token);
        forged.Headers.Add("X-Forwarded-For", "8.8.8.8");

        // Act
        var info = await host.GetJsonAsync("/System/Endpoint", token);
        using var withHeader = await host.Compat.SendAsync(forged, Cancel);
        var forgedInfo = JsonDocument.Parse(await withHeader.Content.ReadAsStringAsync(Cancel)).RootElement;
        using var anonymous = await host.GetAsync("/System/Endpoint", null);

        // Assert
        info.GetProperty("IsLocal").GetBoolean().Should().BeTrue();
        info.GetProperty("IsInNetwork").GetBoolean().Should().BeTrue();
        forgedInfo.GetRawText().Should().Be(info.GetRawText());
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies /Sessions lists only the caller's own session, filtered by device id, without a token for anyone else, and that a second user sees only theirs.</summary>
    [Fact]
    public async Task Sessions_SignedInApp_SeesOnlyItsOwnSession()
    {
        // Arrange
        await using var host = await CompatBrowseTests.CompatHost.StartAsync();
        await host.CreateGuestAsync();
        var admin = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var guest = await host.TokenAsync(GuestEmail, GuestPassword);

        // Act
        var adminSessions = await host.GetJsonAsync("/Sessions", admin);
        var guestSessions = await host.GetJsonAsync("/Sessions?activeWithinSeconds=960", guest);
        var otherDevice = await host.GetJsonAsync("/Sessions?deviceId=another-device", admin);
        using var withDevice = new HttpRequestMessage(HttpMethod.Get, "/Sessions?deviceId=tv-1");
        withDevice.Headers.Add("X-Emby-Token", admin);
        withDevice.Headers.TryAddWithoutValidation("Authorization", "MediaBrowser Client=\"Jellyfin Android TV\", Device=\"Google TV\", DeviceId=\"tv-1\", Version=\"0.19.0\"");
        using var sameDeviceResponse = await host.Compat.SendAsync(withDevice, Cancel);
        var sameDevice = JsonDocument.Parse(await sameDeviceResponse.Content.ReadAsStringAsync(Cancel)).RootElement;
        using var anonymous = await host.GetAsync("/Sessions", null);

        // Assert
        adminSessions.GetArrayLength().Should().Be(1);
        var session = adminSessions[0];
        session.GetProperty("UserId").GetString().Should().Be(host.AdminProfileId.ToString("N"));
        session.GetProperty("UserName").GetString().Should().NotBeNullOrEmpty();
        session.GetProperty("Id").GetString().Should().NotBeNullOrEmpty();
        session.GetProperty("IsActive").GetBoolean().Should().BeTrue();
        guestSessions.GetArrayLength().Should().Be(1);
        guestSessions[0].GetProperty("UserName").GetString().Should().Be("Gost");
        guestSessions[0].GetProperty("Id").GetString().Should().NotBe(session.GetProperty("Id").GetString());
        otherDevice.GetArrayLength().Should().Be(0);
        sameDevice.GetArrayLength().Should().Be(1);
        sameDevice[0].GetProperty("DeviceId").GetString().Should().Be("tv-1");
        sameDevice[0].GetProperty("Client").GetString().Should().Be("Jellyfin Android TV");
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies /Users: a server admin gets every profile as a user, anyone else only themselves, and no one gets it without a token.</summary>
    [Fact]
    public async Task Users_AdminAndGuest_AdminSeesAllGuestSeesOnlyThemselves()
    {
        // Arrange
        await using var host = await CompatBrowseTests.CompatHost.StartAsync();
        var guestProfile = await host.CreateGuestAsync();
        var admin = await host.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var guest = await host.TokenAsync(GuestEmail, GuestPassword);

        // Act
        var all = await host.GetJsonAsync("/Users?isHidden=false", admin);
        var own = await host.GetJsonAsync("/Users", guest);
        using var anonymous = await host.GetAsync("/Users", null);

        // Assert
        all.EnumerateArray().Select(user => user.GetProperty("Id").GetString()).Should()
            .BeEquivalentTo(host.AdminProfileId.ToString("N"), guestProfile.ToString("N"));
        all.EnumerateArray().Single(user => user.GetProperty("Id").GetString() == host.AdminProfileId.ToString("N"))
            .GetProperty("Policy").GetProperty("IsAdministrator").GetBoolean().Should().BeTrue();
        all.EnumerateArray().Single(user => user.GetProperty("Id").GetString() == guestProfile.ToString("N"))
            .GetProperty("Policy").GetProperty("IsAdministrator").GetBoolean().Should().BeFalse();
        own.GetArrayLength().Should().Be(1);
        own[0].GetProperty("Id").GetString().Should().Be(guestProfile.ToString("N"));
        own[0].GetProperty("Name").GetString().Should().Be("Gost");
        own[0].GetProperty("Policy").GetProperty("IsAdministrator").GetBoolean().Should().BeFalse();
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        all.GetRawText().Should().NotContain("AccessToken", "no token or device identifier of any user is part of the answer");
    }
}
