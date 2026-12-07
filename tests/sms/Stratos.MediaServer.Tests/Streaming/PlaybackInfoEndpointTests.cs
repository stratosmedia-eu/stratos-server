// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Items;
using Stratos.Core.Streaming.Profiles;
using Stratos.Sdk.Errors;
using Stratos.Sdk;
using Stratos.Sdk.Playback;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Streaming;

/// <summary>
/// <c>POST /api/v1/items/{id}/playback-info</c> end to end (STR-02): direct play with an absolute URL that works as it is,
/// a decision that needs a session on a server without one, the visibility filter, an item without a file, and the
/// built-in profiles.
/// </summary>
public sealed class PlaybackInfoEndpointTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-playback-tests-{Guid.NewGuid():N}");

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
    /// Verifies direct play: an H.264/AAC Matroska file on the Samsung profile is <c>directPlay</c> with no reasons, the URL is
    /// absolute and carries the stream token, a client without any header gets the file from it, and the answer is not cached.
    /// </summary>
    [Fact]
    public async Task PlaybackInfo_FileTheDevicePlays_ReturnsAnAbsoluteUrlThatWorks()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        await SetStreamsAsync(world, world.LocalFilm.Id, "h264", "aac");

        // Act
        using var response = await world.Client.PostAsJsonAsync(
            $"/api/v1/items/{world.LocalFilm.Id}/playback-info", new PlaybackInfoRequest(SamsungTizenProfile.Profile), StratosJson.Options, Cancel);
        var info = (await response.Content.ReadFromJsonAsync<PlaybackInfoResponse>(StratosJson.Options, Cancel))!;
        using var anonymous = new HttpClient();
        var bytes = await anonymous.GetByteArrayAsync(info.StreamUrl, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        info.Method.Should().Be(PlayMethod.DirectPlay);
        info.Reasons.Should().BeEmpty();
        info.SessionId.Should().BeNull();
        info.ContentType.Should().Be("video/x-matroska");
        info.StreamUrl.Should().StartWith($"{world.Client.BaseAddress!.GetLeftPart(UriPartial.Authority)}/api/v1/items/{world.LocalFilm.Id}/stream?token=");
        info.ExpiresAt.Should().BeAfter(world.Clock.GetUtcNow());
        info.Streams.Should().HaveCount(2);
        info.AudioStreamIndex.Should().Be(1);
        bytes.Should().Equal(world.LocalContent);
    }

    /// <summary>Verifies an ebook profile gets a stream token and the shared stream route serves ranged EPUB bytes.</summary>
    [Fact]
    public async Task PlaybackInfo_EbookProfile_ReturnsRangedFileWithStreamToken()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        const string path = "Novel.epub";
        await File.WriteAllBytesAsync(Path.Combine(_folder, path), world.LocalContent, Cancel);
        var book = MediaItem.Create(Guid.CreateVersion7(), world.LocalLibrary.Id, ItemKind.Book, "Novel", world.Clock.GetUtcNow(),
            rootId: world.LocalLibrary.Roots[0].Id, path: path).Value;
        (await world.Services.GetRequiredService<IMediaItemRepository>().AddAsync(book, Cancel)).IsSuccess.Should().BeTrue();
        var profile = new DeviceProfileDto
        {
            Name = "ebook-reader",
            DirectPlay = [new DirectPlayProfileDto(["epub"], [], [])],
            TranscodeVideoCodecs = [],
            TranscodeAudioCodecs = [],
        };

        // Act
        using var infoResponse = await world.Client.PostAsJsonAsync(
            $"/api/v1/items/{book.Id}/playback-info", new PlaybackInfoRequest(profile), StratosJson.Options, Cancel);
        var info = (await infoResponse.Content.ReadFromJsonAsync<PlaybackInfoResponse>(StratosJson.Options, Cancel))!;
        using var anonymous = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, info.StreamUrl);
        request.Headers.Range = new RangeHeaderValue(12, 27);
        using var rangedFile = await anonymous.SendAsync(request, Cancel);

        // Assert
        infoResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        info.Method.Should().Be(PlayMethod.DirectPlay);
        info.StreamUrl.Should().Contain("/stream?token=");
        rangedFile.StatusCode.Should().Be(HttpStatusCode.PartialContent);
        rangedFile.Content.Headers.ContentRange!.ToString().Should().Be($"bytes 12-27/{StreamWorld.FileSize}");
        (await rangedFile.Content.ReadAsByteArrayAsync(Cancel)).Should().Equal(world.LocalContent[12..28]);
    }

    /// <summary>
    /// Verifies the Constellation fields (CONST-01): the answer names the server, always carries the load, and summarises the
    /// video (1080p, SDR so no HDR format); the bitrate is omitted because the test file has no running time.
    /// </summary>
    [Fact]
    public async Task PlaybackInfo_Always_CarriesServerIdLoadAndVideoSummary()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        await SetStreamsAsync(world, world.LocalFilm.Id, "h264", "aac");
        var serverInfo = (await world.Client.GetFromJsonAsync<Stratos.Sdk.Server.ServerInfoDto>("/api/v1/system/info", StratosJson.Options, Cancel))!;

        // Act
        using var response = await world.Client.PostAsJsonAsync(
            $"/api/v1/items/{world.LocalFilm.Id}/playback-info", new PlaybackInfoRequest(SamsungTizenProfile.Profile), StratosJson.Options, Cancel);
        var info = (await response.Content.ReadFromJsonAsync<PlaybackInfoResponse>(StratosJson.Options, Cancel))!;

        // Assert
        info.ServerId.Should().Be(serverInfo.Id);
        info.Load.Should().NotBeNull();
        info.Load!.TranscodeSlotsFree.Should().BeGreaterThan(0);
        info.VideoWidth.Should().Be(1920);
        info.VideoHeight.Should().Be(1080);
        info.Hdr.Should().BeNull();
        info.Bitrate.Should().BeNull();
    }

    /// <summary>
    /// Verifies that a file the device needs converted (DTS audio on the Samsung profile) is answered with 422
    /// <c>playback.transcodeUnavailable</c> on a server without a usable FFmpeg.
    /// </summary>
    [Fact]
    public async Task PlaybackInfo_NeedsConversionWithoutFfmpeg_Returns422()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder, null, "--Ffmpeg:Path=/nonexistent/ffmpeg");
        await SetStreamsAsync(world, world.LocalFilm.Id, "h264", "dts");

        // Act
        using var response = await world.Client.PostAsJsonAsync(
            $"/api/v1/items/{world.LocalFilm.Id}/playback-info", new PlaybackInfoRequest(SamsungTizenProfile.Profile), StratosJson.Options, Cancel);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsDto>(StratosJson.Options, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        problem!.Extensions!["code"].GetString().Should().Be("playback.transcodeUnavailable");
    }

    /// <summary>Verifies that a profile without access to the item gets 404, like for an item that does not exist.</summary>
    [Fact]
    public async Task PlaybackInfo_ItemTheProfileMayNotSee_Returns404()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        using var guest = world.WithToken(await world.GuestAsync());

        // Act
        using var hidden = await guest.PostAsJsonAsync(
            $"/api/v1/items/{world.LocalFilm.Id}/playback-info", new PlaybackInfoRequest(SamsungTizenProfile.Profile), StratosJson.Options, Cancel);
        using var missing = await world.Client.PostAsJsonAsync(
            $"/api/v1/items/{Guid.CreateVersion7()}/playback-info", new PlaybackInfoRequest(SamsungTizenProfile.Profile), StratosJson.Options, Cancel);

        // Assert
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies the request checks: an oversized profile and a negative bitrate cap are 400 with the field named.</summary>
    [Fact]
    public async Task PlaybackInfo_InvalidRequest_Returns400()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var huge = SamsungTizenProfile.Profile with { SubtitleFormats = [.. Enumerable.Range(0, 65).Select(index => $"sub{index}")] };

        // Act
        using var tooMany = await world.Client.PostAsJsonAsync($"/api/v1/items/{world.LocalFilm.Id}/playback-info", new PlaybackInfoRequest(huge), StratosJson.Options, Cancel);
        using var negative = await world.Client.PostAsJsonAsync(
            $"/api/v1/items/{world.LocalFilm.Id}/playback-info", new PlaybackInfoRequest(SamsungTizenProfile.Profile, MaxBitrate: -1), StratosJson.Options, Cancel);

        // Assert
        tooMany.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await tooMany.Content.ReadAsStringAsync(Cancel)).Should().Contain("deviceProfile.subtitleFormats");
        negative.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>Verifies the checks of the device's own report (GAPS #71): too many entries and an entry without its codec are 400.</summary>
    [Fact]
    public async Task PlaybackInfo_InvalidDeviceCapabilities_Returns400()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var tooMany = new DeviceCapabilitiesDto { VideoCodecs = [.. Enumerable.Range(0, 65).Select(index => new CodecLimitDto($"codec{index}"))] };
        var profile = JsonSerializer.Serialize(SamsungTizenProfile.Profile, StratosJson.Options);
        using var nameless = new StringContent(
            $$"""{ "deviceProfile": {{profile}}, "deviceCapabilities": { "audioCodecs": [ { "maxChannels": 2 } ] } }""", Encoding.UTF8, "application/json");

        // Act
        using var many = await world.Client.PostAsJsonAsync(
            $"/api/v1/items/{world.LocalFilm.Id}/playback-info", new PlaybackInfoRequest(SamsungTizenProfile.Profile, DeviceCapabilities: tooMany), StratosJson.Options, Cancel);
        using var noCodec = await world.Client.PostAsync($"/api/v1/items/{world.LocalFilm.Id}/playback-info", nameless, Cancel);

        // Assert
        many.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await many.Content.ReadAsStringAsync(Cancel)).Should().Contain("deviceCapabilities.videoCodecs");
        noCodec.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// Verifies that the device profile's name, which the client chooses, reaches the log on one line and without control
    /// characters, and that a name longer than a profile name can be is refused (SEC-R4, L1).
    /// </summary>
    [Fact]
    public async Task PlaybackInfo_DeviceProfileNameWithLineBreaks_IsLoggedOnOneLine()
    {
        // Arrange
        using var logs = new CollectingLoggerProvider();
        await using var world = await StreamWorld.StartAsync(_folder, logs);
        await SetStreamsAsync(world, world.LocalFilm.Id, "h264", "aac");
        var forged = SamsungTizenProfile.Profile with { Name = "tv\r\n[INF] Forged\u2028line\u0007" };
        var tooLong = SamsungTizenProfile.Profile with { Name = new string('x', 101) };

        // Act
        using var response = await world.Client.PostAsJsonAsync(
            $"/api/v1/items/{world.LocalFilm.Id}/playback-info", new PlaybackInfoRequest(forged), StratosJson.Options, Cancel);
        using var refused = await world.Client.PostAsJsonAsync(
            $"/api/v1/items/{world.LocalFilm.Id}/playback-info", new PlaybackInfoRequest(tooLong), StratosJson.Options, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var entry = logs.Entries.Should().ContainSingle(log => log.Message.StartsWith($"Playback of {world.LocalFilm.Id} on ", StringComparison.Ordinal)).Subject;
        entry.Message.Should().Contain("on tv[INF] Forgedline:");
        entry.Message.Should().NotContainAny("\r", "\n", "\u2028", "\u0007");
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync(Cancel)).Should().Contain("deviceProfile.name");
    }

    /// <summary>Verifies the built-in profiles: the list has the three, one is found by name, an unknown name is 404.</summary>
    [Fact]
    public async Task DeviceProfiles_BuiltIn_AreListedAndFound()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);

        // Act
        var all = await world.Client.GetFromJsonAsync<DeviceProfileDto[]>("/api/v1/device-profiles", StratosJson.Options, Cancel);
        var one = await world.Client.GetFromJsonAsync<DeviceProfileDto>("/api/v1/device-profiles/android-tv-media3", StratosJson.Options, Cancel);
        using var unknown = await world.Client.GetAsync("/api/v1/device-profiles/roku", Cancel);

        // Assert
        all!.Select(profile => profile.Name).Should().Equal("samsung-tizen", "android-tv-media3", "desktop-mpv");
        one!.TranscodeVideoCodecs.Should().Equal(AndroidTvMedia3Profile.Profile.TranscodeVideoCodecs);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static async Task SetStreamsAsync(StreamWorld world, Guid itemId, string videoCodec, string audioCodec)
    {
        MediaStream[] streams =
        [
            MediaStream.Create(0, MediaStreamKind.Video, videoCodec, width: 1920, height: 1080, level: 41, bitDepth: 8, frameRate: 23.976, hdr: HdrFormat.Sdr, isDefault: true).Value,
            MediaStream.Create(1, MediaStreamKind.Audio, audioCodec, channels: 6, isDefault: true, language: "en").Value,
        ];
        (await world.Services.GetRequiredService<IMediaItemRepository>().ReplaceStreamsAsync(itemId, streams, Cancel)).IsSuccess.Should().BeTrue();
    }
}
