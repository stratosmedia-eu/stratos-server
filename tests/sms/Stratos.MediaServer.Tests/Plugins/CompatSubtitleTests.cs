// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Items;
using Stratos.Core.Subtitles;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk.Playback;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>
/// Subtitles in the Jellyfin apps end to end (JFC-04.3), through the compat port: the delivery method and URL of every
/// subtitle stream in the answer to PlaybackInfo, the subtitle routes in the forms the apps use, and the visibility filter.
/// </summary>
public sealed class CompatSubtitleTests : IDisposable
{
    private const string WebProfile = """
        {"DeviceProfile":{"Name":"Jellyfin Web","DirectPlayProfiles":[{"Container":"mkv","Type":"Video","VideoCodec":"h264","AudioCodec":"aac"}],
         "SubtitleProfiles":[{"Format":"vtt","Method":"External"},{"Format":"ass","Method":"External"},{"Format":"ssa","Method":"External"}]}}
        """;

    private static readonly DateTimeOffset _modified = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-compat-sub-{Guid.NewGuid():N}");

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
    /// Verifies the answer of PlaybackInfo for a web-like profile that takes WebVTT and ASS as files: text subtitles, embedded
    /// and in a file, are External with a URL of the route and the app's token; a picture subtitle is Encode; choosing the
    /// text sidecar keeps direct play (no burn-in).
    /// </summary>
    [Fact]
    public async Task PlaybackInfo_ProfileTakingFiles_DeliversTextSubtitlesAsExternalUrls()
    {
        // Arrange
        await using var world = await CompatPlaybackTests.CompatWorld.StartAsync(_folder);
        var item = await SeedAsync(world);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var id = item.Id.ToString("N");

        // Act
        using var response = await world.SendAsync(HttpMethod.Post, $"/Items/{id}/PlaybackInfo?SubtitleStreamIndex=4", token, WebProfile);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var source = document.RootElement.GetProperty("MediaSources").EnumerateArray().Single();
        source.GetProperty("SupportsDirectPlay").GetBoolean().Should().BeTrue("a text subtitle the app takes as a file needs no burn-in");
        source.GetProperty("DefaultSubtitleStreamIndex").GetInt32().Should().Be(4);
        var subtitles = source.GetProperty("MediaStreams").EnumerateArray().Where(stream => stream.GetProperty("Type").GetString() == "Subtitle").ToArray();
        subtitles.Select(stream => stream.GetProperty("Index").GetInt32()).Should().Equal(2, 3, 4);
        var embedded = subtitles[0];
        embedded.GetProperty("DeliveryMethod").GetString().Should().Be("External");
        embedded.GetProperty("DeliveryUrl").GetString().Should().Be($"/Videos/{id}/{id}/Subtitles/2/0/Stream.vtt?ApiKey={Uri.EscapeDataString(token)}");
        embedded.GetProperty("IsTextSubtitleStream").GetBoolean().Should().BeTrue();
        subtitles[1].GetProperty("DeliveryMethod").GetString().Should().Be("Encode");
        subtitles[1].GetProperty("IsTextSubtitleStream").GetBoolean().Should().BeFalse();
        subtitles[1].TryGetProperty("DeliveryUrl", out _).Should().BeFalse();
        subtitles[2].GetProperty("DeliveryMethod").GetString().Should().Be("External");
        subtitles[2].GetProperty("IsExternal").GetBoolean().Should().BeTrue();
        subtitles[2].GetProperty("Language").GetString().Should().Be("hrv");
    }

    /// <summary>Verifies that a profile that lists SubRip as an embedded format gets Embed for the file's own track, and that a profile without subtitle profiles gets Encode.</summary>
    [Fact]
    public async Task PlaybackInfo_EmbedProfileAndNoProfiles_DeliverEmbedAndEncode()
    {
        // Arrange
        await using var world = await CompatPlaybackTests.CompatWorld.StartAsync(_folder);
        var item = await SeedAsync(world);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        const string embedProfile = """{"DeviceProfile":{"DirectPlayProfiles":[{"Container":"mkv","Type":"Video","VideoCodec":"h264","AudioCodec":"aac"}],"SubtitleProfiles":[{"Format":"srt","Method":"Embed"}]}}""";
        const string bareProfile = """{"DeviceProfile":{"DirectPlayProfiles":[{"Container":"mkv","Type":"Video","VideoCodec":"h264","AudioCodec":"aac"}]}}""";

        // Act
        using var embed = await world.SendAsync(HttpMethod.Post, $"/Items/{item.Id:N}/PlaybackInfo", token, embedProfile);
        using var bare = await world.SendAsync(HttpMethod.Post, $"/Items/{item.Id:N}/PlaybackInfo", token, bareProfile);
        using var embedDocument = JsonDocument.Parse(await embed.Content.ReadAsStringAsync(Cancel));
        using var bareDocument = JsonDocument.Parse(await bare.Content.ReadAsStringAsync(Cancel));

        // Assert
        Delivery(embedDocument).Should().Equal("Embed", "Encode", "Encode");
        Delivery(bareDocument).Should().Equal("Encode", "Encode", "Encode");
    }

    /// <summary>
    /// Verifies the subtitle route in the forms the apps use (the long form with the start position, an <c>ApiKey</c> or a header
    /// token): a SubRip sidecar in Croatian cp1250 comes out as WebVTT or SubRip in UTF-8, with the time map on request.
    /// </summary>
    [Fact]
    public async Task SubtitleRoute_Sidecar_IsDeliveredInTheFormatAsked()
    {
        // Arrange
        await using var world = await CompatPlaybackTests.CompatWorld.StartAsync(_folder);
        var item = await SeedAsync(world);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var id = item.Id.ToString("N");

        // Act
        using var vtt = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/{id}/Subtitles/4/0/Stream.vtt?ApiKey={token}", null);
        using var srt = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/{id}/Subtitles/4/Stream.srt", token);
        using var mapped = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/{id}/Subtitles/4/Stream.vtt?addVttTimeMap=true", token);

        // Assert
        vtt.StatusCode.Should().Be(HttpStatusCode.OK);
        vtt.Content.Headers.ContentType!.MediaType.Should().Be("text/vtt");
        (await vtt.Content.ReadAsStringAsync(Cancel)).Should().Be("WEBVTT\n\n00:00:01.000 --> 00:00:02.000\nŠuma žubori, čovječe\n");
        srt.StatusCode.Should().Be(HttpStatusCode.OK);
        (await srt.Content.ReadAsStringAsync(Cancel)).Should().Contain("Šuma žubori, čovječe");
        (await mapped.Content.ReadAsStringAsync(Cancel)).Should().StartWith("WEBVTT\nX-TIMESTAMP-MAP=MPEGTS:900000,LOCAL:00:00:00.000\n");
    }

    /// <summary>Verifies the JSON form (<c>js</c>, CAPI-22) on both routes: TrackEvents in ticks, and a later start position drops the cue.</summary>
    [Fact]
    public async Task SubtitleRoute_Js_DeliversTrackEventsInTicks()
    {
        // Arrange
        await using var world = await CompatPlaybackTests.CompatWorld.StartAsync(_folder);
        var item = await SeedAsync(world);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var id = item.Id.ToString("N");

        // Act
        using var plain = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/{id}/Subtitles/4/Stream.js?ApiKey={token}", null);
        using var later = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/{id}/Subtitles/4/30000000/Stream.js", token);

        // Assert
        plain.StatusCode.Should().Be(HttpStatusCode.OK);
        plain.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        (await plain.Content.ReadAsStringAsync(Cancel)).Should().Be(
            "{\"TrackEvents\":[{\"Id\":\"1\",\"Text\":\"Šuma žubori, čovječe\",\"StartPositionTicks\":10000000,\"EndPositionTicks\":20000000}]}");
        (await later.Content.ReadAsStringAsync(Cancel)).Should().Be("{\"TrackEvents\":[]}");
    }

    /// <summary>
    /// Verifies the refusals: no token is 401; a hidden item, a wrong media source id, an unknown format, a picture
    /// subtitle and a track that does not exist are 404, with no body (Jellyfin's errors have none).
    /// </summary>
    [Fact]
    public async Task SubtitleRoute_Refusals_AreUnauthorizedOrNotFound()
    {
        // Arrange
        await using var world = await CompatPlaybackTests.CompatWorld.StartAsync(_folder);
        var item = await SeedAsync(world);
        await world.Streams.GuestAsync();
        var guest = await world.TokenAsync(Stratos.MediaServer.Tests.Streaming.StreamWorld.GuestEmail, Stratos.MediaServer.Tests.Streaming.StreamWorld.GuestPassword);
        var admin = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var id = item.Id.ToString("N");

        // Act
        var statuses = new List<HttpStatusCode>();
        foreach (var (path, token) in new (string, string?)[]
        {
            ($"/Videos/{id}/{id}/Subtitles/4/Stream.vtt", null),
            ($"/Videos/{id}/{id}/Subtitles/4/Stream.vtt", guest),
            ($"/Videos/{id}/{Guid.NewGuid():N}/Subtitles/4/Stream.vtt", admin),
            ($"/Videos/{id}/{id}/Subtitles/4/Stream.xyz", admin),
            ($"/Videos/{id}/{id}/Subtitles/3/Stream.vtt", admin),
            ($"/Videos/{id}/{id}/Subtitles/9/Stream.vtt", admin),
            ($"/Videos/{Guid.NewGuid():N}/{id}/Subtitles/4/Stream.vtt", admin),
        })
        {
            using var response = await world.SendAsync(HttpMethod.Get, path, token);
            statuses.Add(response.StatusCode);
        }

        // Assert
        statuses.Should().Equal(
            HttpStatusCode.Unauthorized, HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound);
    }

    private static string[] Delivery(JsonDocument document) =>
        [.. document.RootElement.GetProperty("MediaSources").EnumerateArray().Single().GetProperty("MediaStreams").EnumerateArray()
            .Where(stream => stream.GetProperty("Type").GetString() == "Subtitle")
            .Select(stream => stream.GetProperty("DeliveryMethod").GetString()!)];

    // A film with an embedded SubRip track (2), an embedded PGS track (3) and a Croatian cp1250 SubRip sidecar (4).
    private async Task<MediaItem> SeedAsync(CompatPlaybackTests.CompatWorld world)
    {
        Directory.CreateDirectory(Path.Combine(_folder, "Gamma"));
        await File.WriteAllBytesAsync(Path.Combine(_folder, "Gamma", "Gamma.mkv"), [0, 0, 0, 0], Cancel);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var srt = Encoding.GetEncoding(1250).GetBytes("1\r\n00:00:01,000 --> 00:00:02,000\r\nŠuma žubori, čovječe\r\n");
        await File.WriteAllBytesAsync(Path.Combine(_folder, "Gamma", "Gamma.hr.srt"), srt, Cancel);
        var item = await world.Streams.AddLocalItemAsync("Gamma", "Gamma/Gamma.mkv");
        await using var scope = world.Streams.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IMediaItemRepository>().ReplaceStreamsAsync(
            item.Id,
            [
                MediaStream.Create(0, MediaStreamKind.Video, "h264", width: 1920, height: 1080).Value,
                MediaStream.Create(1, MediaStreamKind.Audio, "aac", channels: 2, language: "eng", isDefault: true).Value,
                MediaStream.Create(2, MediaStreamKind.Subtitle, "subrip", language: "eng").Value,
                MediaStream.Create(3, MediaStreamKind.Subtitle, "hdmv_pgs_subtitle", language: "eng").Value,
            ],
            Cancel);
        await scope.ServiceProvider.GetRequiredService<IExternalSubtitleStore>().ReplaceAsync(
            item.Id,
            [new ExternalSubtitle(item.Id, "Gamma/Gamma.hr.srt", "subrip", "hrv", null, false, false, false, srt.Length, _modified)],
            Cancel);
        return item;
    }
}
