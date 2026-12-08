// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Stratos.Core.Items;
using Stratos.Core.Scanning;
using Stratos.Core.Streaming.Profiles;
using Stratos.MediaServer.Tests.Auth;
using Stratos.MediaServer.Tests.Streaming;
using Stratos.Sdk.Items;
using Stratos.Sdk.Playback;
using Stratos.Sdk.Progress;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>
/// Direct play in the Jellyfin apps end to end (JFC-04a), through the compat port with a Jellyfin token: PlaybackInfo for a
/// scanned film, the stream with ranges from a local and from a non-local root in every token form the apps use, hidden
/// items, the playback reports, the encoding settings, the bitrate test, and that the token never reaches the log.
/// </summary>
public sealed class CompatPlaybackTests : IDisposable
{
    private const string Header = "MediaBrowser Client=\"Jellyfin Web\", Device=\"Samsung Smart TV\", DeviceId=\"tizen-test-1\", Version=\"10.11.0\"";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-compat-play-{Guid.NewGuid():N}");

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
    /// Verifies PlaybackInfo (POST with a body and GET) for a scanned film: one media source with the item's id, direct play
    /// and direct stream on, transcoding off, the probed streams, size and container, a play session id, and a
    /// DirectStreamUrl that names the stream route and the app's token.
    /// </summary>
    [Fact]
    public async Task PlaybackInfo_ScannedFilm_OffersOneDirectPlaySource()
    {
        // Arrange
        await using var world = await CompatWorld.StartAsync(_folder);
        await using (var scope = world.Streams.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IMediaItemRepository>().ReplaceStreamsAsync(
                world.Streams.LocalFilm.Id,
                [MediaStream.Create(0, MediaStreamKind.Video, "h264", width: 1920, height: 1080).Value, MediaStream.Create(1, MediaStreamKind.Audio, "aac", channels: 2, language: "hrv", isDefault: true).Value],
                Cancel);
        }

        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var id = world.Streams.LocalFilm.Id.ToString("N");

        // Act
        using var posted = await world.SendAsync(HttpMethod.Post, $"/Items/{id}/PlaybackInfo?UserId={Guid.NewGuid():N}&StartTimeTicks=0&IsPlayback=true", token, """{"DeviceProfile":{"MaxStreamingBitrate":120000000},"EnableDirectPlay":true}""");
        using var got = await world.SendAsync(HttpMethod.Get, $"/Items/{id}/PlaybackInfo", token);
        using var document = JsonDocument.Parse(await posted.Content.ReadAsStringAsync(Cancel));

        // Assert
        posted.StatusCode.Should().Be(HttpStatusCode.OK);
        got.StatusCode.Should().Be(HttpStatusCode.OK);
        var root = document.RootElement;
        root.GetProperty("PlaySessionId").GetString().Should().MatchRegex("^[0-9a-f]{32}$");
        var source = root.GetProperty("MediaSources").EnumerateArray().Should().ContainSingle().Subject;
        source.GetProperty("Id").GetString().Should().Be(id);
        source.GetProperty("Protocol").GetString().Should().Be("File");
        source.GetProperty("Container").GetString().Should().Be("mkv");
        source.GetProperty("Size").GetInt64().Should().Be(StreamWorld.FileSize);
        source.GetProperty("SupportsDirectPlay").GetBoolean().Should().BeTrue();
        source.GetProperty("SupportsDirectStream").GetBoolean().Should().BeTrue();
        source.GetProperty("SupportsTranscoding").GetBoolean().Should().BeFalse();
        source.GetProperty("DefaultAudioStreamIndex").GetInt32().Should().Be(1);
        source.GetProperty("MediaStreams").EnumerateArray().Select(stream => stream.GetProperty("Codec").GetString()).Should().Equal("h264", "aac");
        source.TryGetProperty("Path", out _).Should().BeFalse("the path of the file is never sent");
        var url = source.GetProperty("DirectStreamUrl").GetString()!;
        url.Should().StartWith($"/Videos/{id}/stream.mkv?Static=true&mediaSourceId={id}").And.EndWith($"&ApiKey={Uri.EscapeDataString(token)}");

        // The URL works as it is.
        using var followed = await world.SendAsync(HttpMethod.Get, url, null, range: new RangeHeaderValue(10, 19));
        followed.StatusCode.Should().Be(HttpStatusCode.PartialContent);
        (await followed.Content.ReadAsByteArrayAsync(Cancel)).Should().Equal(world.Streams.LocalContent[10..20]);
    }

    /// <summary>Verifies that a split film resumes in the correct file on both ports and keeps one progress record.</summary>
    [Fact]
    public async Task PlaybackInfo_StackedMovie_PartsShareFilmProgress()
    {
        await using var world = await CompatWorld.StartAsync(_folder);
        var film = world.Streams.LocalFilm;
        var items = world.Streams.Services.GetRequiredService<IMediaItemRepository>();
        (await items.UpdateAsync(film.WithDuration(300_000).Value, Cancel)).IsSuccess.Should().BeTrue();
        var partId = Guid.CreateVersion7();
        const string relativePath = "movie-cd2.mkv";
        byte[] partBytes = [21, 64, 121, 253];
        await File.WriteAllBytesAsync(Path.Combine(_folder, relativePath), partBytes, Cancel);
        await world.Streams.Services.GetRequiredService<IScanStore>().AddPartAsync(
            new ItemPart(partId, film.Id, world.Streams.LocalLibrary.Roots[0].Id, relativePath, 2, null, partBytes.Length, world.Streams.Clock.GetUtcNow()), Cancel);
        var part = await items.GetByIdAsync(partId, Cancel);
        Assert.NotNull(part);
        (await items.UpdateAsync(part.WithDuration(200_000).Value, Cancel)).IsSuccess.Should().BeTrue();
        (await items.ReplaceStreamsAsync(partId,
            [MediaStream.Create(0, MediaStreamKind.Video, "h264", width: 1920, height: 1080).Value,
             MediaStream.Create(1, MediaStreamKind.Audio, "aac", channels: 2, isDefault: true).Value], Cancel)).IsSuccess.Should().BeTrue();

        var native = world.Streams.Client;
        var detail = await native.GetFromJsonAsync<MediaItemDetailDto>($"/api/v1/items/{film.Id}", StratosJson.Options, Cancel);
        Assert.NotNull(detail);
        detail.Parts.Should().Equal(new MediaPartDto(film.Id, 300_000), new MediaPartDto(partId, 200_000));
        detail.DurationMs.Should().Be(500_000);
        var single = await native.GetFromJsonAsync<MediaItemDetailDto>($"/api/v1/items/{world.Streams.RemoteFilm.Id}", StratosJson.Options, Cancel);
        Assert.NotNull(single);
        single.Parts.Should().BeEmpty();
        using var nativePlayback = await native.PostAsJsonAsync($"/api/v1/items/{film.Id}/playback-info",
            new PlaybackInfoRequest(SamsungTizenProfile.Profile, StartPositionMs: 320_000), StratosJson.Options, Cancel);
        nativePlayback.StatusCode.Should().Be(HttpStatusCode.OK);
        var info = await nativePlayback.Content.ReadFromJsonAsync<PlaybackInfoResponse>(StratosJson.Options, Cancel);
        Assert.NotNull(info);
        (info.ItemId, info.PartId, info.PartPositionMs).Should().Be((film.Id, partId, 20_000L));
        using var anonymous = new HttpClient();
        (await anonymous.GetByteArrayAsync(info.StreamUrl, Cancel)).Should().Equal(partBytes);

        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        using var extra = await world.SendAsync(HttpMethod.Get, $"/Videos/{film.Id:N}/AdditionalParts", token);
        extra.StatusCode.Should().Be(HttpStatusCode.OK);
        using var extraDocument = JsonDocument.Parse(await extra.Content.ReadAsStringAsync(Cancel));
        extraDocument.RootElement.GetProperty("Items")[0].GetProperty("Id").GetString().Should().Be(partId.ToString("N"));
        using var singleParts = await world.SendAsync(HttpMethod.Get, $"/Videos/{world.Streams.RemoteFilm.Id:N}/AdditionalParts", token);
        using var singlePartsDocument = JsonDocument.Parse(await singleParts.Content.ReadAsStringAsync(Cancel));
        singlePartsDocument.RootElement.GetProperty("TotalRecordCount").GetInt32().Should().Be(0);
        using var compatFilm = await world.SendAsync(HttpMethod.Get, $"/Items/{film.Id:N}", token);
        using var compatFilmDocument = JsonDocument.Parse(await compatFilm.Content.ReadAsStringAsync(Cancel));
        compatFilmDocument.RootElement.GetProperty("PartCount").GetInt32().Should().Be(2);
        compatFilmDocument.RootElement.GetProperty("RunTimeTicks").GetInt64().Should().Be(5_000_000_000);
        compatFilmDocument.RootElement.GetProperty("MediaSources")[0].GetProperty("RunTimeTicks").GetInt64().Should().Be(3_000_000_000);
        using var compatInfo = await world.SendAsync(HttpMethod.Get, $"/Items/{film.Id:N}/PlaybackInfo?StartTimeTicks=3200000000", token);
        using var compatDocument = JsonDocument.Parse(await compatInfo.Content.ReadAsStringAsync(Cancel));
        compatDocument.RootElement.GetProperty("MediaSources")[0].GetProperty("Id").GetString().Should().Be(partId.ToString("N"));
        using var selected = await world.SendAsync(HttpMethod.Get, $"/Items/{film.Id:N}/PlaybackInfo?MediaSourceId={partId:N}&StartTimeTicks=200000000", token);
        using var selectedDocument = JsonDocument.Parse(await selected.Content.ReadAsStringAsync(Cancel));
        selectedDocument.RootElement.GetProperty("MediaSources")[0].GetProperty("Id").GetString().Should().Be(partId.ToString("N"));
        using var stream = await world.SendAsync(HttpMethod.Get, $"/Videos/{film.Id:N}/stream?MediaSourceId={partId:N}", token);
        (await stream.Content.ReadAsByteArrayAsync(Cancel)).Should().Equal(partBytes);

        using var firstProgress = await native.PostAsJsonAsync("/api/v1/accounts/me/progress",
            new ProgressReport(film.Id, 290_000, IsPaused: true), StratosJson.Options, Cancel);
        firstProgress.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var firstSaved = await native.GetFromJsonAsync<UserItemDataDto>($"/api/v1/accounts/me/progress/{film.Id}", StratosJson.Options, Cancel);
        Assert.NotNull(firstSaved);
        (firstSaved.PositionMs, firstSaved.IsPlayed).Should().Be((290_000L, false));

        using var progress = await world.SendAsync(HttpMethod.Post, "/Sessions/Playing/Progress", token,
            JsonSerializer.Serialize(new { ItemId = film.Id, MediaSourceId = partId, PositionTicks = 200_000_000L, IsPaused = true }));
        progress.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var saved = await native.GetFromJsonAsync<UserItemDataDto>($"/api/v1/accounts/me/progress/{film.Id}", StratosJson.Options, Cancel);
        Assert.NotNull(saved);
        (saved.PositionMs, saved.IsPlayed).Should().Be((320_000L, false));
        var nativeResume = await native.GetFromJsonAsync<MediaItemSummaryDto[]>("/api/v1/accounts/me/continue", StratosJson.Options, Cancel);
        var nativeContinuing = nativeResume.Should().ContainSingle().Subject;
        (nativeContinuing.Id, nativeContinuing.DurationMs).Should().Be((film.Id, 500_000L));
        using var partWatchlist = await native.PutAsync($"/api/v1/accounts/me/watchlist/{partId}", null, Cancel);
        partWatchlist.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var resume = await world.SendAsync(HttpMethod.Get, "/UserItems/Resume", token);
        using var resumeDocument = JsonDocument.Parse(await resume.Content.ReadAsStringAsync(Cancel));
        var continuing = resumeDocument.RootElement.GetProperty("Items").EnumerateArray().Should().ContainSingle().Subject;
        continuing.GetProperty("Id").GetString().Should().Be(film.Id.ToString("N"));
        continuing.GetProperty("RunTimeTicks").GetInt64().Should().Be(5_000_000_000);
        continuing.GetProperty("UserData").GetProperty("PlayedPercentage").GetDouble().Should().Be(64);
        using var finished = await native.PostAsJsonAsync("/api/v1/accounts/me/progress",
            new ProgressReport(partId, 190_000, IsPaused: true), StratosJson.Options, Cancel);
        finished.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var watched = await native.GetFromJsonAsync<UserItemDataDto>($"/api/v1/accounts/me/progress/{film.Id}", StratosJson.Options, Cancel);
        Assert.NotNull(watched);
        (watched.PositionMs, watched.IsPlayed).Should().Be((0L, true));
        using var partProgress = await world.SendAsync(HttpMethod.Get, $"/UserItems/{partId:N}/UserData", token);
        using var partProgressDocument = JsonDocument.Parse(await partProgress.Content.ReadAsStringAsync(Cancel));
        partProgressDocument.RootElement.GetProperty("Played").GetBoolean().Should().BeTrue();

        await world.Streams.GuestAsync();
        var guest = await world.TokenAsync(StreamWorld.GuestEmail, StreamWorld.GuestPassword);
        using var hiddenParts = await world.SendAsync(HttpMethod.Get, $"/Videos/{film.Id:N}/AdditionalParts", guest);
        using var hiddenPlayback = await world.SendAsync(HttpMethod.Get, $"/Items/{partId:N}/PlaybackInfo", guest);
        hiddenParts.StatusCode.Should().Be(HttpStatusCode.NotFound);
        hiddenPlayback.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// Verifies the stream of a file on a non-local root (the storage provider's stream) in every form the apps use:
    /// jellyfin-web's <c>stream.{container}?Static=true&amp;ApiKey=</c>, Android TV's <c>stream?static=true</c> with the
    /// MediaBrowser header, Moonfin's <c>api_key</c>, X-Emby-Token, and HEAD; a range is 206 with exactly those bytes.
    /// </summary>
    [Fact]
    public async Task Stream_NonLocalRoot_ServesRangesInEveryTokenForm()
    {
        // Arrange
        await using var world = await CompatWorld.StartAsync(_folder);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var id = world.Streams.RemoteFilm.Id.ToString("N");
        var expected = world.Streams.RemoteContent[30_000..31_000];
        var range = new RangeHeaderValue(30_000, 30_999);

        // Act
        using var web = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/stream.mp4?Static=true&mediaSourceId={id}&deviceId=tizen-test-1&ApiKey={token}", null, range: range);
        using var androidTv = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/stream?static=true&mediaSourceId={id}", token, range: range, mediaBrowser: true);
        using var moonfin = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/stream?static=true&api_key={token}", null, range: range);
        using var embyToken = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/stream.mp4", token, range: range);
        using var head = await world.SendAsync(HttpMethod.Head, $"/Videos/{id}/stream.mp4?Static=true&ApiKey={token}", null);
        using var anonymous = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/stream.mp4?Static=true", null);
        using var wrongToken = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/stream.mp4?Static=true&ApiKey=not-a-token", null);

        // Assert
        foreach (var response in new[] { web, androidTv, moonfin, embyToken })
        {
            response.StatusCode.Should().Be(HttpStatusCode.PartialContent);
            response.Content.Headers.ContentRange!.ToString().Should().Be($"bytes 30000-30999/{StreamWorld.FileSize}");
            response.Content.Headers.ContentType!.MediaType.Should().Be("video/mp4");
            (await response.Content.ReadAsByteArrayAsync(Cancel)).Should().Equal(expected);
        }

        head.StatusCode.Should().Be(HttpStatusCode.OK);
        head.Content.Headers.ContentLength.Should().Be(StreamWorld.FileSize);
        head.Headers.AcceptRanges.Should().Contain("bytes");
        world.Streams.Remote.ReadPositions.Should().Contain(30_000).And.NotContain(0);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        wrongToken.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Verifies the visibility filter (D-13): for an account that may see no library, PlaybackInfo and the stream of a film are
    /// 404, exactly as for an item that does not exist; a series (no file) has no PlaybackInfo either.
    /// </summary>
    [Fact]
    public async Task CompatPlayback_HiddenOrFilelessItems_AreNotFound()
    {
        // Arrange
        await using var world = await CompatWorld.StartAsync(_folder);
        await world.Streams.GuestAsync();
        var guest = await world.TokenAsync(StreamWorld.GuestEmail, StreamWorld.GuestPassword);
        var admin = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var id = world.Streams.LocalFilm.Id.ToString("N");
        var library = world.Streams.LocalLibrary.Id.ToString("N");

        // Act
        using var info = await world.SendAsync(HttpMethod.Post, $"/Items/{id}/PlaybackInfo", guest, "{}");
        using var stream = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/stream.mkv?Static=true", guest, range: new RangeHeaderValue(0, 9));
        using var missing = await world.SendAsync(HttpMethod.Post, $"/Items/{Guid.NewGuid():N}/PlaybackInfo", admin, "{}");
        using var missingStream = await world.SendAsync(HttpMethod.Get, $"/Videos/{Guid.NewGuid():N}/stream", admin);
        using var view = await world.SendAsync(HttpMethod.Post, $"/Items/{library}/PlaybackInfo", admin, "{}");

        // Assert
        info.StatusCode.Should().Be(HttpStatusCode.NotFound);
        stream.StatusCode.Should().Be(HttpStatusCode.NotFound);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        missingStream.StatusCode.Should().Be(HttpStatusCode.NotFound);
        view.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await stream.Content.ReadAsByteArrayAsync(Cancel)).Should().BeEmpty("Jellyfin's errors have no body");
    }

    /// <summary>
    /// Verifies the routes the apps call around playback: the four playback reports are 204 (until JFC-05), the encoding
    /// settings are Jellyfin's defaults and other settings keys are 404, and the bitrate test sends as many bytes as asked
    /// (Jellyfin's default without a size, 400 outside 1 to 100,000,000).
    /// </summary>
    [Fact]
    public async Task PlaybackReports_SettingsAndBitrateTest_AnswerAsTheAppsExpect()
    {
        // Arrange
        await using var world = await CompatWorld.StartAsync(_folder);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var report = $$"""{"ItemId":"{{world.Streams.LocalFilm.Id:N}}","PositionTicks":100000000,"PlayMethod":"DirectPlay","PlaySessionId":"abc"}""";

        // Act
        var reports = new List<HttpStatusCode>();
        foreach (var path in new[] { "/Sessions/Playing", "/Sessions/Playing/Progress", "/Sessions/Playing/Stopped", "/Sessions/Playing/Ping?playSessionId=abc" })
        {
            using var response = await world.SendAsync(HttpMethod.Post, path, token, report);
            reports.Add(response.StatusCode);
        }

        using var encoding = await world.SendAsync(HttpMethod.Get, "/System/Configuration/encoding", token);
        using var network = await world.SendAsync(HttpMethod.Get, "/System/Configuration/network", token);
        using var bitrate = await world.SendAsync(HttpMethod.Get, "/Playback/BitrateTest?Size=500000", token);
        using var defaultSize = await world.SendAsync(HttpMethod.Get, "/Playback/BitrateTest", token);
        using var tooLarge = await world.SendAsync(HttpMethod.Get, "/Playback/BitrateTest?Size=100000001", token);
        using var zero = await world.SendAsync(HttpMethod.Get, "/Playback/BitrateTest?Size=0", token);
        using var anonymousReport = await world.SendAsync(HttpMethod.Post, "/Sessions/Playing", null, report);
        using var settings = JsonDocument.Parse(await encoding.Content.ReadAsStringAsync(Cancel));

        // Assert
        reports.Should().AllBeEquivalentTo(HttpStatusCode.NoContent);
        encoding.StatusCode.Should().Be(HttpStatusCode.OK);
        settings.RootElement.GetProperty("EnableFallbackFont").GetBoolean().Should().BeFalse();
        settings.RootElement.GetProperty("HardwareAccelerationType").GetString().Should().Be("none");
        settings.RootElement.GetProperty("HardwareDecodingCodecs").EnumerateArray().Select(codec => codec.GetString()).Should().Equal("h264", "vc1");
        network.StatusCode.Should().Be(HttpStatusCode.NotFound);
        bitrate.StatusCode.Should().Be(HttpStatusCode.OK);
        bitrate.Content.Headers.ContentType!.MediaType.Should().Be("application/octet-stream");
        (await bitrate.Content.ReadAsByteArrayAsync(Cancel)).Should().HaveCount(500_000);
        (await defaultSize.Content.ReadAsByteArrayAsync(Cancel)).Should().HaveCount(102_400);
        tooLarge.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        zero.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        anonymousReport.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Verifies that the Jellyfin token in a stream URL never reaches the log, with every category at Trace: not for a stream,
    /// not for PlaybackInfo (whose answer carries it), and not for an unknown route that the compat log records.
    /// </summary>
    [Fact]
    public async Task TokenInStreamUrls_AnyRoute_IsNeverLogged()
    {
        // Arrange
        using var logs = new CollectingLoggerProvider();
        await using var world = await CompatWorld.StartAsync(_folder, logs);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var id = world.Streams.LocalFilm.Id.ToString("N");

        // Act
        using var stream = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/stream.mkv?Static=true&ApiKey={token}", null, range: new RangeHeaderValue(0, 0));
        using var info = await world.SendAsync(HttpMethod.Post, $"/Items/{id}/PlaybackInfo?api_key={token}", null, "{}");
        using var unknown = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/live.m3u8?api_key={token}", null);

        // Assert
        stream.StatusCode.Should().Be(HttpStatusCode.PartialContent);
        info.StatusCode.Should().Be(HttpStatusCode.OK);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        logs.Entries.Should().Contain(entry => entry.Message.Contains("Unknown compat route", StringComparison.Ordinal), "the unknown-route log was written");
        logs.Entries.Should().NotContain(entry => entry.Message.Contains(token, StringComparison.Ordinal));
        logs.Entries.Should().NotContain(entry => entry.Exception != null && entry.Exception.ToString().Contains(token, StringComparison.Ordinal));
    }

    /// <summary>
    /// Verifies a transcode for a Jellyfin app (JFC-04b) with the real FFmpeg: a jellyfin-web style profile that plays MP4 only
    /// gets no direct play for a Matroska film, but a <c>TranscodingUrl</c> on <c>/Videos/{id}/master.m3u8</c> with the session
    /// and the token; the URL, the media playlist, the init segment and a segment work without any header; another account
    /// cannot open the session; <c>DELETE /Videos/ActiveEncodings</c> ends it.
    /// </summary>
    [Fact]
    public async Task PlaybackInfo_ProfileWithoutMatroska_TranscodesThroughTheJellyfinHlsRoutes()
    {
        // Arrange
        Assert.SkipUnless(TestFfmpeg.IsInstalled, TestFfmpeg.Missing);
        await using var world = await CompatWorld.StartAsync(_folder);
        var itemId = await AddFilmAsync(world.Streams);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var id = itemId.ToString("N");
        const string profile = """
            {"DeviceProfile":{"Name":"jellyfin-web test","MaxStreamingBitrate":20000000,
              "DirectPlayProfiles":[{"Container":"mp4,m4v","Type":"Video","VideoCodec":"h264","AudioCodec":"aac"}],
              "TranscodingProfiles":[{"Container":"ts","Type":"Video","VideoCodec":"h264","AudioCodec":"aac","Protocol":"hls","Context":"Streaming","MaxAudioChannels":"2"}],
              "CodecProfiles":[{"Type":"Video","Codec":"h264","Conditions":[{"Condition":"LessThanEqual","Property":"VideoLevel","Value":"51","IsRequired":false}]}],
              "SubtitleProfiles":[{"Format":"srt","Method":"External"}]},
             "EnableDirectPlay":true,"EnableTranscoding":true}
            """;

        // Act
        using var response = await world.SendAsync(HttpMethod.Post, $"/Items/{id}/PlaybackInfo?UserId={Guid.NewGuid():N}", token, profile);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));
        var source = document.RootElement.GetProperty("MediaSources")[0];
        var playSessionId = document.RootElement.GetProperty("PlaySessionId").GetString()!;
        var url = source.GetProperty("TranscodingUrl").GetString()!;
        using var master = await world.SendAsync(HttpMethod.Get, url, null);
        var masterText = await master.Content.ReadAsStringAsync(Cancel);
        var mediaUrl = $"/Videos/{id}/" + masterText.Split('\n').First(line => line.StartsWith("main.m3u8", StringComparison.Ordinal));
        var media = await (await world.SendAsync(HttpMethod.Get, mediaUrl, null)).Content.ReadAsStringAsync(Cancel);
        var initUrl = $"/Videos/{id}/" + media.Split('\n').First(line => line.StartsWith("#EXT-X-MAP", StringComparison.Ordinal)).Split('"')[1];
        var segmentUrl = $"/Videos/{id}/" + media.Split('\n').First(line => line.StartsWith("hls1/main/0.mp4", StringComparison.Ordinal));
        using var init = await world.SendAsync(HttpMethod.Get, initUrl, null);
        using var segment = await world.SendAsync(HttpMethod.Get, segmentUrl, null);
        await world.Streams.GuestAsync();
        var guest = await world.TokenAsync(StreamWorld.GuestEmail, StreamWorld.GuestPassword);
        using var foreign = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/master.m3u8?PlaySessionId={playSessionId}", guest);
        using var stop = await world.SendAsync(HttpMethod.Delete, $"/Videos/ActiveEncodings?deviceId=tizen-test-1&playSessionId={playSessionId}", token);
        using var after = await world.SendAsync(HttpMethod.Get, url, null);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        source.GetProperty("SupportsDirectPlay").GetBoolean().Should().BeFalse();
        source.GetProperty("SupportsTranscoding").GetBoolean().Should().BeTrue();
        source.GetProperty("TranscodingSubProtocol").GetString().Should().Be("hls");
        source.GetProperty("TranscodingContainer").GetString().Should().Be("mp4");
        source.GetProperty("TranscodeReasons").EnumerateArray().Select(each => each.GetString()).Should().Contain("ContainerNotSupported");
        url.Should().StartWith($"/Videos/{id}/master.m3u8?MediaSourceId={id}&PlaySessionId={playSessionId}").And.EndWith($"&api_key={Uri.EscapeDataString(token)}");
        master.StatusCode.Should().Be(HttpStatusCode.OK);
        master.Content.Headers.ContentType!.MediaType.Should().Be("application/vnd.apple.mpegurl");
        media.Should().Contain("#EXT-X-PLAYLIST-TYPE:VOD").And.Contain("hls1/main/-1.mp4?");
        init.StatusCode.Should().Be(HttpStatusCode.OK);
        segment.StatusCode.Should().Be(HttpStatusCode.OK);
        (await segment.Content.ReadAsByteArrayAsync(Cancel)).Length.Should().BeGreaterThan(100);
        foreign.StatusCode.Should().Be(HttpStatusCode.NotFound);
        stop.StatusCode.Should().Be(HttpStatusCode.NoContent);
        after.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// Verifies the refusal: with transcoding switched off by the app, a file it cannot play gets no source it can use and
    /// Jellyfin's <c>NoCompatibleStream</c>.
    /// </summary>
    [Fact]
    public async Task PlaybackInfo_TranscodingOffAndNotPlayable_ReturnsNoCompatibleStream()
    {
        // Arrange
        await using var world = await CompatWorld.StartAsync(_folder);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var id = world.Streams.LocalFilm.Id.ToString("N");
        const string profile = """{"DeviceProfile":{"DirectPlayProfiles":[{"Container":"mp4","Type":"Video"}],"TranscodingProfiles":[{"Container":"ts","Type":"Video","VideoCodec":"h264","AudioCodec":"aac","Protocol":"hls"}]},"EnableTranscoding":false}""";

        // Act
        using var response = await world.SendAsync(HttpMethod.Post, $"/Items/{id}/PlaybackInfo", token, profile);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));

        // Assert
        document.RootElement.GetProperty("ErrorCode").GetString().Should().Be("NoCompatibleStream");
        var source = document.RootElement.GetProperty("MediaSources")[0];
        source.GetProperty("SupportsDirectPlay").GetBoolean().Should().BeFalse();
        source.GetProperty("SupportsTranscoding").GetBoolean().Should().BeFalse();
        source.TryGetProperty("TranscodingUrl", out _).Should().BeFalse();
    }

    private async Task<Guid> AddFilmAsync(StreamWorld world)
    {
        var relative = "Gamma (2003)/Gamma (2003).mkv";
        var path = Path.Combine(_folder, "Gamma (2003)", "Gamma (2003).mkv");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await TestFfmpeg.MakeFilmAsync(path, 20_000, Cancel);
        var item = Core.Items.MediaItem.Create(
            Guid.CreateVersion7(), world.LocalLibrary.Id, Sdk.ItemKind.Movie, "Gamma", world.Clock.GetUtcNow(),
            rootId: world.LocalLibrary.Roots[0].Id, path: relative, durationMs: 20_000).Value;
        var items = world.Services.GetRequiredService<IMediaItemRepository>();
        (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        (await items.ReplaceStreamsAsync(
            item.Id,
            [MediaStream.Create(0, MediaStreamKind.Video, "h264", width: 320, height: 240, level: 30, bitDepth: 8, isDefault: true).Value, MediaStream.Create(1, MediaStreamKind.Audio, "ac3", channels: 2, isDefault: true).Value],
            Cancel)).IsSuccess.Should().BeTrue();
        return item.Id;
    }

    // The direct-play world (StreamWorld) with the compat port open.
    internal sealed class CompatWorld : IAsyncDisposable
    {
        private CompatWorld(StreamWorld streams, HttpClient compat)
        {
            Streams = streams;
            Compat = compat;
        }

        public StreamWorld Streams { get; }

        public HttpClient Compat { get; }

        public static async Task<CompatWorld> StartAsync(string folder, ILoggerProvider? logs = null)
        {
            string[] args = ["--urls=http://127.0.0.1:0;http://127.0.0.1:0", $"--Plugins:jellyfin_compat:HttpPort={TestHost.DynamicCompatPortMarker}"];
            if (logs is not null)
            {
                args = [.. args, "--Logging:LogLevel:Default=Trace", "--Logging:LogLevel:Microsoft.AspNetCore=Trace"];
            }

            var streams = await StreamWorld.StartAsync(folder, logs, args);
            var port = new Uri(streams.Running.App.Urls.ElementAt(^2)).Port;
            return new CompatWorld(streams, new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") });
        }

        public async Task<string> TokenAsync(string userName, string password)
        {
            var body = JsonSerializer.Serialize(new { Username = userName, Pw = password });
            using var response = await SendAsync(HttpMethod.Post, "/Users/AuthenticateByName", null, body, mediaBrowser: true);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));
            return document.RootElement.GetProperty("AccessToken").GetString()!;
        }

        // The token goes into X-Emby-Token, or into the MediaBrowser header when mediaBrowser is set; null sends none.
        public Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? token, string? json = null, RangeHeaderValue? range = null, bool mediaBrowser = false)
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

            request.Headers.Range = range;
            return Compat.SendAsync(request, Cancel);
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
