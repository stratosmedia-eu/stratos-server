// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Items;
using Stratos.Core.Items.Texts;
using Stratos.MediaServer.Tests.Auth;
using Stratos.MediaServer.Tests.Streaming;
using Stratos.Sdk;
using Stratos.Sdk.Items;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>
/// Progress and the home rows in the Jellyfin apps end to end (JFC-05), through the compat port with a Jellyfin token, and
/// compared with the native API of the same profile: what the TV stops, any other client resumes.
/// </summary>
public sealed class CompatProgressTests : IDisposable
{
    private const long Minute = 60_000;
    private const long TicksPerMinute = Minute * 10_000;
    private const string Header = "MediaBrowser Client=\"Jellyfin Web\", Device=\"Samsung Smart TV\", DeviceId=\"tizen-test-1\", Version=\"10.11.0\"";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-compat-progress-{Guid.NewGuid():N}");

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
    /// Verifies the reports of one playback: start, progress, and stop store the position (ticks to milliseconds), the film
    /// shows in Resume with its user data and in the native Continue watching at the same position, a stop past 90 % marks it
    /// played and takes it out of Resume, and a failed stop changes nothing.
    /// </summary>
    [Fact]
    public async Task Reports_StartProgressStop_ResumeOnAnyClient()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var film = await world.AddFilmAsync("Dune", "Dune/Dune.mkv");
        var id = film.ToString("N");
        var profile = world.Streams.Claim("profile").ToString("N");

        // Act
        using var start = await world.SendAsync(HttpMethod.Post, "/Sessions/Playing", token, Body(id, 5 * TicksPerMinute));
        world.Streams.Clock.Advance(TimeSpan.FromSeconds(11));
        using var progress = await world.SendAsync(HttpMethod.Post, "/Sessions/Playing/Progress", token, Body(id, 20 * TicksPerMinute, ",\"IsPaused\":false"));
        var resume = await GetAsync(world, $"/UserItems/Resume?UserId={profile}&Limit=12&MediaTypes=Video&Fields=PrimaryImageAspectRatio", token);
        var resumeOfUser = await GetAsync(world, $"/Users/{profile}/Items/Resume?Limit=12", token);
        var native = await world.Streams.Client.GetFromJsonAsync<IReadOnlyList<MediaItemSummaryDto>>("/api/v1/accounts/me/continue", StratosJson.Options, Cancel);
        using var failed = await world.SendAsync(HttpMethod.Post, "/Sessions/Playing/Stopped", token, Body(id, 0, ",\"Failed\":true"));
        var afterFailed = await GetAsync(world, "/UserItems/Resume", token);
        using var stopped = await world.SendAsync(HttpMethod.Post, "/Sessions/Playing/Stopped", token, Body(id, 95 * TicksPerMinute));
        var afterStop = await GetAsync(world, "/UserItems/Resume", token);
        var item = await GetAsync(world, $"/Users/{profile}/Items/{id}", token, array: false);

        // Assert
        start.StatusCode.Should().Be(HttpStatusCode.NoContent);
        progress.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var first = resume.GetProperty("Items").EnumerateArray().Should().ContainSingle().Subject;
        first.GetProperty("Id").GetString().Should().Be(id);
        first.GetProperty("UserData").GetProperty("PlaybackPositionTicks").GetInt64().Should().Be(20 * TicksPerMinute);
        resume.GetProperty("TotalRecordCount").GetInt32().Should().Be(1);
        resumeOfUser.GetProperty("Items").EnumerateArray().Select(each => each.GetProperty("Id").GetString()).Should().Equal(id);
        native!.Select(each => each.Id).Should().Equal([film]);
        native![0].UserData!.PositionMs.Should().Be(20 * Minute);
        failed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        afterFailed.GetProperty("Items").GetArrayLength().Should().Be(1, "a failed playback keeps the earlier position");
        stopped.StatusCode.Should().Be(HttpStatusCode.NoContent);
        afterStop.GetProperty("Items").GetArrayLength().Should().Be(0);
        item.GetProperty("UserData").GetProperty("Played").GetBoolean().Should().BeTrue();
    }

    /// <summary>
    /// Verifies the user data routes (CAPI-13): the data of one item in both route forms, a thumbs up and down and clearing it
    /// through the rating routes, that an item hidden from Continue through the native route leaves the compat Resume row and
    /// comes back when shown again, and the 404s. Jellyfin has no HideFromResume route, so compat maps none.
    /// </summary>
    [Fact]
    public async Task UserDataRatingAndHide_BothRouteForms_FollowTheProfilesState()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var film = (await world.AddFilmAsync("Arrival", "Arrival/Arrival.mkv")).ToString("N");
        var profile = world.Streams.Claim("profile").ToString("N");
        using var started = await world.SendAsync(HttpMethod.Post, "/Sessions/Playing", token, Body(film, 5 * TicksPerMinute));

        // Act
        var data = await GetAsync(world, $"/UserItems/{film}/UserData", token, array: false);
        var dataOfUser = await GetAsync(world, $"/Users/{profile}/Items/{film}/UserData", token, array: false);
        var liked = await SendJsonAsync(world, HttpMethod.Post, $"/UserItems/{film}/Rating?likes=true", token);
        var disliked = await SendJsonAsync(world, HttpMethod.Post, $"/Users/{profile}/Items/{film}/Rating?likes=false", token);
        var cleared = await SendJsonAsync(world, HttpMethod.Delete, $"/UserItems/{film}/Rating", token);
        using var hidden = await world.Streams.Client.PutAsync($"/api/v1/accounts/me/continue/{film}/hidden", null, Cancel);
        var hiddenData = await GetAsync(world, $"/UserItems/{film}/UserData", token, array: false);
        var resumeHidden = await GetAsync(world, "/UserItems/Resume", token);
        var native = await world.Streams.Client.GetFromJsonAsync<IReadOnlyList<MediaItemSummaryDto>>("/api/v1/accounts/me/continue", StratosJson.Options, Cancel);
        using var shown = await world.Streams.Client.DeleteAsync($"/api/v1/accounts/me/continue/{film}/hidden", Cancel);
        var resumeShown = await GetAsync(world, "/UserItems/Resume", token);
        using var someoneElse = await world.SendAsync(HttpMethod.Get, $"/Users/{Guid.NewGuid():N}/Items/{film}/UserData", token);
        using var unknown = await world.SendAsync(HttpMethod.Get, $"/UserItems/{Guid.NewGuid():N}/UserData", token);
        using var unknownRating = await world.SendAsync(HttpMethod.Post, $"/UserItems/{Guid.NewGuid():N}/Rating?likes=true", token);
        using var anonymous = await world.SendAsync(HttpMethod.Get, $"/UserItems/{film}/UserData", null);

        // Assert
        data.GetProperty("PlaybackPositionTicks").GetInt64().Should().Be(5 * TicksPerMinute);
        data.TryGetProperty("Likes", out _).Should().BeFalse();
        dataOfUser.GetRawText().Should().Be(data.GetRawText());
        (liked.GetProperty("Likes").GetBoolean(), liked.GetProperty("Rating").GetDouble()).Should().Be((true, 10d), "5 stars is 10 on Jellyfin's scale");
        (disliked.GetProperty("Likes").GetBoolean(), disliked.GetProperty("Rating").GetDouble()).Should().Be((false, 2d));
        cleared.TryGetProperty("Likes", out _).Should().BeFalse();
        cleared.TryGetProperty("Rating", out _).Should().BeFalse();
        hidden.StatusCode.Should().Be(HttpStatusCode.NoContent);
        hiddenData.GetProperty("PlaybackPositionTicks").GetInt64().Should().Be(5 * TicksPerMinute, "the position stays");
        resumeHidden.GetProperty("Items").GetArrayLength().Should().Be(0);
        native.Should().BeEmpty("the native row is the same row");
        shown.StatusCode.Should().Be(HttpStatusCode.NoContent);
        resumeShown.GetProperty("Items").GetArrayLength().Should().Be(1);
        someoneElse.StatusCode.Should().Be(HttpStatusCode.NotFound);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        unknownRating.StatusCode.Should().Be(HttpStatusCode.NotFound);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies both edit routes update the same playback state, rating and watchlist flag as native reads.</summary>
    [Fact]
    public async Task UpdateUserData_BothRoutes_RoundTripExplicitPlaybackAndRating()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var film = (await world.AddFilmAsync("Arrival", "Arrival/Arrival.mkv")).ToString("N");
        var profile = world.Streams.Claim("profile").ToString("N");
        var modern = $"/UserItems/{film}/UserData";
        var legacy = $"/Users/{profile}/Items/{film}/UserData";

        // Act
        var initial = await SendJsonAsync(world, HttpMethod.Post, $"{modern}?userId={profile}", token,
            """{"PlaybackPositionTicks":300000000,"Played":false,"Rating":6.5,"Likes":false,"IsFavorite":true,"Other":{"Ignored":true}}""");
        var nativeProgress = await world.Streams.Client.GetFromJsonAsync<Stratos.Sdk.Progress.UserItemDataDto>($"/api/v1/accounts/me/progress/{film}", StratosJson.Options, Cancel);
        var nativeRating = await world.Streams.Client.GetFromJsonAsync<MediaItemDetailDto>($"/api/v1/items/{film}", StratosJson.Options, Cancel);
        var updated = await SendJsonAsync(world, HttpMethod.Post, legacy, token, """{"played":true,"likes":false,"isFavorite":false}""");
        var reread = await GetAsync(world, modern, token, array: false);
        var rereadLegacy = await GetAsync(world, legacy, token, array: false);
        var nativeUpdated = await world.Streams.Client.GetFromJsonAsync<MediaItemDetailDto>($"/api/v1/items/{film}", StratosJson.Options, Cancel);

        // Assert
        initial.GetProperty("PlaybackPositionTicks").GetInt64().Should().Be(300_000_000);
        initial.GetProperty("Played").GetBoolean().Should().BeFalse();
        initial.GetProperty("Rating").GetDouble().Should().Be(7);
        initial.GetProperty("Likes").GetBoolean().Should().BeTrue("the numeric rating takes precedence");
        initial.GetProperty("IsFavorite").GetBoolean().Should().BeTrue();
        initial.TryGetProperty("Other", out _).Should().BeFalse();
        nativeProgress!.PositionMs.Should().Be(30_000);
        nativeProgress.IsPlayed.Should().BeFalse();
        nativeRating!.MyRating.Should().Be(3.5);
        nativeRating.UserData!.InWatchlist.Should().BeTrue();
        updated.GetProperty("PlaybackPositionTicks").GetInt64().Should().Be(0);
        updated.GetProperty("Played").GetBoolean().Should().BeTrue();
        updated.GetProperty("Rating").GetDouble().Should().Be(2);
        updated.GetProperty("Likes").GetBoolean().Should().BeFalse();
        updated.GetProperty("IsFavorite").GetBoolean().Should().BeFalse();
        reread.GetRawText().Should().Be(updated.GetRawText());
        rereadLegacy.GetRawText().Should().Be(updated.GetRawText());
        nativeUpdated!.MyRating.Should().Be(1);
        nativeUpdated.UserData!.IsPlayed.Should().BeTrue();
        nativeUpdated.UserData.PositionMs.Should().Be(0);
        nativeUpdated.UserData.InWatchlist.Should().BeNull();
    }

    /// <summary>Verifies that a supplied date is stored and echoing playback fields during a favourite edit keeps it.</summary>
    [Fact]
    public async Task UpdateUserData_FavoriteEcho_KeepsTheLastPlayedDate()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var film = (await world.AddFilmAsync("Arrival", "Arrival/Arrival.mkv")).ToString("N");
        var route = $"/UserItems/{film}/UserData";
        var playedAt = new DateTimeOffset(2020, 3, 5, 6, 0, 0, TimeSpan.Zero);

        // Act
        var first = await SendJsonAsync(world, HttpMethod.Post, route, token,
            """{"PlaybackPositionTicks":1800000000,"Played":false,"LastPlayedDate":"2020-03-05T06:00:00Z"}""");
        var echoed = await SendJsonAsync(world, HttpMethod.Post, route, token,
            """{"PlaybackPositionTicks":1800000000,"Played":false,"IsFavorite":true}""");
        var stored = await world.Streams.Client.GetFromJsonAsync<Stratos.Sdk.Progress.UserItemDataDto>(
            $"/api/v1/accounts/me/progress/{film}", StratosJson.Options, Cancel);

        // Assert
        first.GetProperty("LastPlayedDate").GetDateTimeOffset().Should().Be(playedAt);
        echoed.GetProperty("LastPlayedDate").GetDateTimeOffset().Should().Be(playedAt);
        echoed.GetProperty("IsFavorite").GetBoolean().Should().BeTrue();
        stored!.LastPlayedAt.Should().Be(playedAt);
        stored.PositionMs.Should().Be(180_000);
    }

    /// <summary>Verifies that full user data can mark a container as a favourite despite its lack of a playback file.</summary>
    /// <param name="asSeason">Whether to mark the season or its series.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateUserData_FullContainerUserData_AppliesTheFavorite(bool asSeason)
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var series = await world.AddAsync(ItemKind.Series, "Severance", null, null, null);
        var container = asSeason ? await world.AddAsync(ItemKind.Season, "Season 1", series, 1, null) : series;

        // Act
        var updated = await SendJsonAsync(world, HttpMethod.Post, $"/UserItems/{container:N}/UserData", token,
            """{"PlaybackPositionTicks":0,"Played":false,"IsFavorite":true}""");
        var stored = await world.Streams.Client.GetFromJsonAsync<MediaItemDetailDto>(
            $"/api/v1/items/{container:N}", StratosJson.Options, Cancel);

        // Assert
        updated.GetProperty("IsFavorite").GetBoolean().Should().BeTrue();
        updated.TryGetProperty("LastPlayedDate", out _).Should().BeFalse();
        stored!.UserData!.InWatchlist.Should().BeTrue();
    }

    /// <summary>Verifies the edit routes reject unauthenticated, hidden, mismatched and invalid requests.</summary>
    [Fact]
    public async Task UpdateUserData_InvisibleItemWrongProfileOrInvalidInput_IsRefused()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        var admin = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        await world.Streams.GuestAsync();
        var guest = await world.TokenAsync(StreamWorld.GuestEmail, StreamWorld.GuestPassword);
        var film = (await world.AddFilmAsync("Arrival", "Arrival/Arrival.mkv")).ToString("N");
        var modern = $"/UserItems/{film}/UserData";
        var other = Guid.NewGuid().ToString("N");
        const string update = """{"Rating":7,"IsFavorite":true}""";

        // Act
        using var anonymous = await world.SendAsync(HttpMethod.Post, modern, null, update);
        using var hidden = await world.SendAsync(HttpMethod.Post, modern, guest, update);
        using var wrongPath = await world.SendAsync(HttpMethod.Post, $"/Users/{other}/Items/{film}/UserData", admin, update);
        using var wrongQuery = await world.SendAsync(HttpMethod.Post, $"{modern}?userId={other}", admin, update);
        using var unknown = await world.SendAsync(HttpMethod.Post, $"/UserItems/{other}/UserData", admin, update);
        using var format = await world.SendAsync(HttpMethod.Post, modern, admin, "[]");
        using var invalid = await world.SendAsync(HttpMethod.Post, modern, admin, """{"Played":true,"Rating":11}""");
        using var invalidType = await world.SendAsync(HttpMethod.Post, modern, admin, """{"Played":true,"IsFavorite":[]}""");
        using var invalidDate = await world.SendAsync(HttpMethod.Post, modern, admin, """{"Played":true,"LastPlayedDate":"invalid"}""");
        var native = await world.Streams.Client.GetFromJsonAsync<MediaItemDetailDto>($"/api/v1/items/{film}", StratosJson.Options, Cancel);

        // Assert
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        wrongPath.StatusCode.Should().Be(HttpStatusCode.NotFound);
        wrongQuery.StatusCode.Should().Be(HttpStatusCode.NotFound);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        format.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        invalidType.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        invalidDate.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        native!.MyRating.Should().BeNull();
        (native.UserData?.IsPlayed ?? false).Should().BeFalse();
    }

    /// <summary>Verifies the played marks (both route generations), their answer, and that the user id in the path must be the caller's own.</summary>
    [Fact]
    public async Task PlayedMarks_MarkAndUnmark_AnswerWithUserData()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var film = (await world.AddFilmAsync("Arrival", "Arrival/Arrival.mkv")).ToString("N");
        var profile = world.Streams.Claim("profile").ToString("N");

        // Act
        using var played = await world.SendAsync(HttpMethod.Post, $"/Users/{profile}/PlayedItems/{film}", token);
        var playedBody = JsonDocument.Parse(await played.Content.ReadAsStringAsync(Cancel)).RootElement;
        using var unplayed = await world.SendAsync(HttpMethod.Delete, $"/Users/{profile}/PlayedItems/{film}", token);
        var unplayedBody = JsonDocument.Parse(await unplayed.Content.ReadAsStringAsync(Cancel)).RootElement;
        using var playedNew = await world.SendAsync(HttpMethod.Post, $"/UserPlayedItems/{film}?userId={profile}", token);
        using var unplayedNew = await world.SendAsync(HttpMethod.Delete, $"/UserPlayedItems/{film}", token);
        using var someoneElse = await world.SendAsync(HttpMethod.Post, $"/Users/{Guid.NewGuid():N}/PlayedItems/{film}", token);
        using var unknown = await world.SendAsync(HttpMethod.Post, $"/Users/{profile}/PlayedItems/{Guid.NewGuid():N}", token);
        using var anonymous = await world.SendAsync(HttpMethod.Post, $"/Users/{profile}/PlayedItems/{film}", null);

        // Assert
        played.StatusCode.Should().Be(HttpStatusCode.OK);
        playedBody.GetProperty("Played").GetBoolean().Should().BeTrue();
        unplayed.StatusCode.Should().Be(HttpStatusCode.OK);
        unplayedBody.GetProperty("Played").GetBoolean().Should().BeFalse();
        playedNew.StatusCode.Should().Be(HttpStatusCode.OK);
        unplayedNew.StatusCode.Should().Be(HttpStatusCode.OK);
        someoneElse.StatusCode.Should().Be(HttpStatusCode.NotFound);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Verifies the favourite marks (GAPS #92, both route generations): they answer with the user data, show on the item and in the
    /// IsFavorite filter, unmarking clears them, and an unknown item, another user id or no token is refused.
    /// </summary>
    [Fact]
    public async Task FavoriteMarks_MarkAndUnmark_ShowOnTheItemAndInTheFilter()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var film = (await world.AddFilmAsync("Sicario", "Sicario/Sicario.mkv")).ToString("N");
        await world.AddFilmAsync("Prisoners", "Prisoners/Prisoners.mkv");
        var profile = world.Streams.Claim("profile").ToString("N");

        // Act
        using var marked = await world.SendAsync(HttpMethod.Post, $"/UserFavoriteItems/{film}", token);
        var markedBody = JsonDocument.Parse(await marked.Content.ReadAsStringAsync(Cancel)).RootElement;
        var item = await GetAsync(world, $"/Users/{profile}/Items/{film}", token, array: false);
        var userData = await GetAsync(world, $"/UserItems/{film}/UserData", token, array: false);
        var nativeItem = await world.Streams.Client.GetFromJsonAsync<MediaItemDetailDto>($"/api/v1/items/{film}", StratosJson.Options, Cancel);
        var filtered = await GetAsync(world, "/Items?Recursive=true&Filters=IsFavorite", token);
        var flagged = await GetAsync(world, "/Items?Recursive=true&IsFavorite=true", token);
        var excluded = await GetAsync(world, "/Items?Recursive=true&IsFavorite=false", token);
        using var unmarked = await world.SendAsync(HttpMethod.Delete, $"/UserFavoriteItems/{film}", token);
        var unmarkedBody = JsonDocument.Parse(await unmarked.Content.ReadAsStringAsync(Cancel)).RootElement;
        var afterwards = await GetAsync(world, "/Items?Recursive=true&Filters=IsFavorite", token);
        using var markedOld = await world.SendAsync(HttpMethod.Post, $"/Users/{profile}/FavoriteItems/{film}", token);
        using var unmarkedOld = await world.SendAsync(HttpMethod.Delete, $"/Users/{profile}/FavoriteItems/{film}", token);
        using var addedNative = await world.Streams.Client.PutAsync($"/api/v1/accounts/me/watchlist/{film}", null, Cancel);
        var nativeFavorite = await GetAsync(world, $"/Users/{profile}/Items/{film}/UserData", token, array: false);
        var nativeFiltered = await GetAsync(world, "/Items?Recursive=true&IsFavorite=true", token);
        using var someoneElse = await world.SendAsync(HttpMethod.Post, $"/Users/{Guid.NewGuid():N}/FavoriteItems/{film}", token);
        using var unknown = await world.SendAsync(HttpMethod.Post, $"/UserFavoriteItems/{Guid.NewGuid():N}", token);
        using var anonymous = await world.SendAsync(HttpMethod.Post, $"/UserFavoriteItems/{film}", null);

        // Assert
        marked.StatusCode.Should().Be(HttpStatusCode.OK);
        markedBody.GetProperty("IsFavorite").GetBoolean().Should().BeTrue();
        item.GetProperty("UserData").GetProperty("IsFavorite").GetBoolean().Should().BeTrue();
        userData.GetProperty("IsFavorite").GetBoolean().Should().BeTrue();
        nativeItem!.UserData!.InWatchlist.Should().BeTrue();
        filtered.GetProperty("Items").EnumerateArray().Select(each => each.GetProperty("Id").GetString()).Should().Equal(film);
        flagged.GetProperty("TotalRecordCount").GetInt32().Should().Be(1);
        excluded.GetProperty("Items").EnumerateArray().Select(each => each.GetProperty("Id").GetString()).Should().NotContain(film);
        unmarked.StatusCode.Should().Be(HttpStatusCode.OK);
        unmarkedBody.GetProperty("IsFavorite").GetBoolean().Should().BeFalse();
        afterwards.GetProperty("TotalRecordCount").GetInt32().Should().Be(0);
        markedOld.StatusCode.Should().Be(HttpStatusCode.OK);
        unmarkedOld.StatusCode.Should().Be(HttpStatusCode.OK);
        addedNative.StatusCode.Should().Be(HttpStatusCode.NoContent);
        nativeFavorite.GetProperty("IsFavorite").GetBoolean().Should().BeTrue();
        nativeFiltered.GetProperty("Items").EnumerateArray().Select(each => each.GetProperty("Id").GetString()).Should().Equal(film);
        someoneElse.StatusCode.Should().Be(HttpStatusCode.NotFound);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Verifies Next Up through the compat port against the native one: the next episode after the played one, narrowed by
    /// series and by a library, and nothing for a series the profile has not touched.
    /// </summary>
    [Fact]
    public async Task NextUp_AfterAPlayedEpisode_MatchesTheNativeRow()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var series = await world.AddAsync(ItemKind.Series, "Severance", null, null, null);
        var season = await world.AddAsync(ItemKind.Season, "Season 1", series, 1, null);
        var first = await world.AddAsync(ItemKind.Episode, "Hello", season, 1, "Severance/S01E01.mkv");
        var second = await world.AddAsync(ItemKind.Episode, "Goodbye", season, 2, "Severance/S01E02.mkv");
        var other = await world.AddAsync(ItemKind.Series, "Andor", null, null, null);
        var profile = world.Streams.Claim("profile").ToString("N");

        // Act
        var before = await GetAsync(world, "/Shows/NextUp?Limit=24", token);
        using var played = await world.SendAsync(HttpMethod.Post, $"/Users/{profile}/PlayedItems/{first:N}", token);
        var after = await GetAsync(world, $"/Shows/NextUp?UserId={profile}&Limit=24&Fields=MediaSourceCount", token);
        var ofSeries = await GetAsync(world, $"/Shows/NextUp?SeriesId={series:N}", token);
        var ofOther = await GetAsync(world, $"/Shows/NextUp?SeriesId={other:N}", token);
        var inLibrary = await GetAsync(world, $"/Shows/NextUp?ParentId={world.Streams.LocalLibrary.Id:N}", token);
        var native = await world.Streams.Client.GetFromJsonAsync<IReadOnlyList<MediaItemSummaryDto>>("/api/v1/accounts/me/next-up", StratosJson.Options, Cancel);

        // Assert
        before.GetProperty("Items").GetArrayLength().Should().Be(0);
        played.StatusCode.Should().Be(HttpStatusCode.OK);
        var next = after.GetProperty("Items").EnumerateArray().Should().ContainSingle().Subject;
        next.GetProperty("Id").GetString().Should().Be(second.ToString("N"));
        next.GetProperty("Type").GetString().Should().Be("Episode");
        next.GetProperty("SeriesName").GetString().Should().Be("Severance");
        after.GetProperty("TotalRecordCount").GetInt32().Should().Be(1);
        ofSeries.GetProperty("Items").GetArrayLength().Should().Be(1);
        ofOther.GetProperty("Items").GetArrayLength().Should().Be(0);
        inLibrary.GetProperty("Items").GetArrayLength().Should().Be(1);
        native!.Select(each => each.Id).Should().Equal(second);
    }

    /// <summary>Verifies that a guest who may see no library can neither report on nor mark nor resume an item, and that a bad body is a 400.</summary>
    [Fact]
    public async Task Progress_HiddenItemOrBadBody_AreRefused()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        var film = (await world.AddFilmAsync("Dune", "Dune/Dune.mkv")).ToString("N");
        await world.Streams.GuestAsync();
        var guest = await world.TokenAsync(StreamWorld.GuestEmail, StreamWorld.GuestPassword);
        var admin = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var guestProfile = Guid.Parse(new Microsoft.IdentityModel.JsonWebTokens.JsonWebToken((await LoginNativeAsync(world, StreamWorld.GuestEmail, StreamWorld.GuestPassword))).GetClaim("profile").Value).ToString("N");

        // Act
        using var report = await world.SendAsync(HttpMethod.Post, "/Sessions/Playing/Progress", guest, Body(film, 20 * TicksPerMinute));
        using var mark = await world.SendAsync(HttpMethod.Post, $"/Users/{guestProfile}/PlayedItems/{film}", guest);
        var resume = await GetAsync(world, "/UserItems/Resume", guest);
        var nextUp = await GetAsync(world, "/Shows/NextUp", guest);
        using var notJson = await world.SendAsync(HttpMethod.Post, "/Sessions/Playing/Progress", admin, "not json");
        using var noItem = await world.SendAsync(HttpMethod.Post, "/Sessions/Playing/Progress", admin, "{\"PositionTicks\":5}");

        // Assert
        report.StatusCode.Should().Be(HttpStatusCode.NotFound);
        mark.StatusCode.Should().Be(HttpStatusCode.NotFound);
        resume.GetProperty("Items").GetArrayLength().Should().Be(0);
        nextUp.GetProperty("Items").GetArrayLength().Should().Be(0);
        notJson.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        noItem.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private static string Body(string itemId, long ticks, string extra = "") =>
        $$"""{"ItemId":"{{itemId}}","PositionTicks":{{ticks}},"PlayMethod":"DirectPlay","PlaySessionId":"abc"{{extra}}}""";

    /// <summary>
    /// Verifies that the stored texts reach the Jellyfin apps (CAPI-11): a list leaves them out unless <c>Fields</c> asks, then carries
    /// overview, tagline, rating and genres of every item (one batch), an item's own page always does, an item without texts
    /// stays plain, and the native latest row carries the overview for the hero banner.
    /// </summary>
    [Fact]
    public async Task Texts_ListsOnFieldsDetailAlways_NativeLatestCarriesOverview()
    {
        // Arrange
        await using var world = await World.StartAsync(_folder);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var dune = await world.AddFilmAsync("Dune", "Dune/Dune.mkv");
        var plain = await world.AddFilmAsync("Plain", "Plain/Plain.mkv");
        await world.Streams.Services.GetRequiredService<IItemTextStore>().SetAsync(
            new ItemTexts(dune, "Spice and sand.", "Fear is the mind-killer.", null, 8.25, ["Sci-Fi", "Adventure"], "tmdb", world.Streams.Clock.GetUtcNow()), Cancel);

        // Act
        var bare = await GetAsync(world, "/Items?Recursive=true&IncludeItemTypes=Movie", token);
        var withFields = await GetAsync(world, "/Items?Recursive=true&IncludeItemTypes=Movie&Fields=Overview,Genres", token);
        var latest = await GetAsync(world, "/Items/Latest?Fields=Overview", token);
        var detail = await GetAsync(world, $"/Items/{dune:N}", token, array: false);
        var plainDetail = await GetAsync(world, $"/Items/{plain:N}", token, array: false);
        var native = await world.Streams.Client.GetFromJsonAsync<IReadOnlyList<MediaItemSummaryDto>>("/api/v1/items/latest", StratosJson.Options, Cancel);

        // Assert
        bare.GetProperty("Items").EnumerateArray().All(each => !each.TryGetProperty("Overview", out _)).Should().BeTrue();
        var found = withFields.GetProperty("Items").EnumerateArray().Single(each => each.GetProperty("Id").GetString() == dune.ToString("N"));
        found.GetProperty("Overview").GetString().Should().Be("Spice and sand.");
        found.GetProperty("Genres").EnumerateArray().Select(each => each.GetString()).Should().Equal("Sci-Fi", "Adventure");
        withFields.GetProperty("Items").EnumerateArray().Single(each => each.GetProperty("Id").GetString() == plain.ToString("N")).TryGetProperty("Overview", out _).Should().BeFalse();
        latest.EnumerateArray().Single(each => each.GetProperty("Id").GetString() == dune.ToString("N")).GetProperty("Overview").GetString().Should().Be("Spice and sand.");
        detail.GetProperty("Overview").GetString().Should().Be("Spice and sand.");
        detail.GetProperty("Taglines").EnumerateArray().Select(each => each.GetString()).Should().Equal("Fear is the mind-killer.");
        detail.GetProperty("CommunityRating").GetSingle().Should().Be(8.25f);
        plainDetail.TryGetProperty("Overview", out _).Should().BeFalse();
        native!.Single(each => each.Id == dune).Overview.Should().Be("Spice and sand.");
        native!.Single(each => each.Id == plain).Overview.Should().BeNull();
    }

    private static async Task<JsonElement> GetAsync(World world, string url, string token, bool array = true)
    {
        using var response = await world.SendAsync(HttpMethod.Get, url, token);
        response.StatusCode.Should().Be(HttpStatusCode.OK, url);
        _ = array;
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement.Clone();
    }

    private static async Task<JsonElement> SendJsonAsync(World world, HttpMethod method, string url, string token, string? json = null)
    {
        using var response = await world.SendAsync(method, url, token, json);
        response.StatusCode.Should().Be(HttpStatusCode.OK, url);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement.Clone();
    }

    private static async Task<string> LoginNativeAsync(World world, string email, string password)
    {
        var login = new Stratos.Sdk.Auth.SignInRequest(email, password, new Stratos.Sdk.Auth.DeviceInfoDto(Guid.CreateVersion7(), "Phone", "SMP", "1.0"));
        using var response = await world.Streams.Anonymous().PostAsJsonAsync("/api/v1/auth/sign-in", login, StratosJson.Options, Cancel);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<Stratos.Sdk.Auth.TokenResponse>(StratosJson.Options, Cancel))!.AccessToken;
    }

    // The direct-play world (StreamWorld) with the compat port open, as in CompatPlaybackTests.
    private sealed class World : IAsyncDisposable
    {
        private World(StreamWorld streams, HttpClient compat)
        {
            Streams = streams;
            Compat = compat;
        }

        public StreamWorld Streams { get; }

        public HttpClient Compat { get; }

        public static async Task<World> StartAsync(string folder)
        {
            var port = GetFreePort();
            var streams = await StreamWorld.StartAsync(folder, null, $"--urls=http://127.0.0.1:0;http://127.0.0.1:{port}", $"--Plugins:jellyfin_compat:HttpPort={port}");
            return new World(streams, new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") });
        }

        public async Task<string> TokenAsync(string userName, string password)
        {
            var body = JsonSerializer.Serialize(new { Username = userName, Pw = password });
            using var response = await SendAsync(HttpMethod.Post, "/Users/AuthenticateByName", null, body, mediaBrowser: true);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));
            return document.RootElement.GetProperty("AccessToken").GetString()!;
        }

        public Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? token, string? json = null, bool mediaBrowser = false)
        {
            var request = new HttpRequestMessage(method, url);
            if (mediaBrowser)
            {
                request.Headers.TryAddWithoutValidation("Authorization", token is null ? Header : $"{Header}, Token=\"{token}\"");
            }
            else if (token is not null)
            {
                request.Headers.Add("X-Emby-Token", token);
            }

            if (json is not null)
            {
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            return Compat.SendAsync(request, Cancel);
        }

        /// <summary>Adds a film of 100 minutes in the local library.</summary>
        public Task<Guid> AddFilmAsync(string title, string path) => AddAsync(ItemKind.Movie, title, null, null, path, 100 * Minute);

        /// <summary>Adds an item to the local library.</summary>
        public async Task<Guid> AddAsync(ItemKind kind, string title, Guid? parentId, int? index, string? path, long? durationMs = null)
        {
            var library = Streams.LocalLibrary;
            var item = MediaItem.Create(
                Guid.CreateVersion7(),
                library.Id,
                kind,
                title,
                Streams.Clock.GetUtcNow(),
                parentId,
                rootId: path is null ? null : library.Roots[0].Id,
                path: path,
                durationMs: durationMs,
                indexNumber: index).Value;
            (await Streams.Services.GetRequiredService<IMediaItemRepository>().AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
            return item.Id;
        }

        public async ValueTask DisposeAsync()
        {
            Compat.Dispose();
            await Streams.DisposeAsync();
        }

        private static int GetFreePort()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
    }
}
