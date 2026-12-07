// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Items;
using Stratos.Core.Subtitles;
using Stratos.MediaServer.Streaming.Hls;
using Stratos.Sdk;
using Stratos.Sdk.Playback;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Streaming;

/// <summary>
/// The HLS sessions end to end with the real FFmpeg (STR-03a): playback-info starts a session, the playlists list every
/// segment with the token, segments are written and sent, a seek far ahead starts FFmpeg again there, the stop endpoint
/// and the idle reaper delete everything, and 100 start/stop cycles leave no FFmpeg process. Skipped with a message when
/// FFmpeg is not installed.
/// </summary>
public sealed partial class HlsSessionTests : IDisposable
{
    private const long DurationMs = 30_000;
    private static readonly string[] _hostArgs = ["--Stratos:Hls:SegmentSeconds=6", "--Stratos:Hls:IdleTimeoutSeconds=60"];

    // A device that plays nothing in Matroska: the H.264 video is copied into HLS, the AC-3 audio re-encoded to AAC.
    private static readonly DeviceProfileDto _mp4Only = new()
    {
        Name = "test-mp4-only",
        DirectPlay = [new(["mp4"], ["h264"], ["aac"])],
        TranscodeVideoCodecs = ["h264"],
        TranscodeAudioCodecs = ["aac"],
        MaxAudioChannels = 2,
    };

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-hls-tests-{Guid.NewGuid():N}");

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
    /// Verifies a remux session: <c>directStream</c> with a session, a master playlist pointing at the media playlist with the
    /// session and token, a VOD media playlist of all five segments, and an init segment and segments that are fMP4.
    /// </summary>
    [Fact]
    public async Task DirectStream_Session_ServesPlaylistsAndSegments()
    {
        // Arrange
        await using var world = await StartAsync();
        var item = await AddFilmAsync(world);

        // Act
        var info = await PlaybackInfoAsync(world, item, _mp4Only);
        using var client = new HttpClient();
        var master = await client.GetStringAsync(info.StreamUrl, Cancel);
        var mediaUrl = new Uri(new Uri(info.StreamUrl), master.Split('\n').First(line => line.StartsWith("main/", StringComparison.Ordinal)));
        var media = await client.GetStringAsync(mediaUrl, Cancel);
        var init = await client.GetByteArrayAsync(new Uri(mediaUrl, MapUri().Match(media).Groups[1].Value), Cancel);
        var first = await client.GetByteArrayAsync(new Uri(mediaUrl, SegmentUris(media)[0]), Cancel);

        // Assert
        info.Method.Should().Be(PlayMethod.DirectStream);
        info.Reasons.Should().Equal(PlaybackReasons.ContainerNotSupported);
        info.SessionId.Should().NotBeNull();
        info.ContentType.Should().Be("application/vnd.apple.mpegurl");
        master.Should().StartWith("#EXTM3U").And.Contain($"session={info.SessionId:N}").And.Contain("token=");
        media.Should().Contain("#EXT-X-PLAYLIST-TYPE:VOD").And.Contain("#EXT-X-ENDLIST");
        SegmentUris(media).Should().HaveCount(5);
        BoxTypes(init).Should().Contain("ftyp").And.Contain("moov");
        BoxTypes(first).Should().Contain("moof");
    }

    /// <summary>
    /// Verifies a start position and a seek: playback-info at 24 s starts FFmpeg at segment 4; asking for segment 0, behind
    /// what that run writes, starts FFmpeg again at 0, and the segment is sent. A transcode (the height limit) is used.
    /// </summary>
    [Fact]
    public async Task Transcode_StartPositionThenSeekBack_RestartsAtTheSegment()
    {
        // Arrange
        await using var world = await StartAsync();
        var item = await AddFilmAsync(world);
        var small = _mp4Only with { DirectPlay = [], MaxHeight = 180 };

        // Act
        var info = await PlaybackInfoAsync(world, item, small, startPositionMs: 24_000, maxBitrate: 4_000_000);
        var session = world.Services.GetRequiredService<HlsSessionManager>().Find(info.SessionId!.Value)!;
        var startedAt = session.RunStart;
        using var client = new HttpClient();
        var master = await client.GetStringAsync(info.StreamUrl, Cancel);
        var mediaUrl = new Uri(new Uri(info.StreamUrl), master.Split('\n').First(line => line.StartsWith("main/", StringComparison.Ordinal)));
        var media = await client.GetStringAsync(mediaUrl, Cancel);
        var first = await client.GetByteArrayAsync(new Uri(mediaUrl, SegmentUris(media)[0]), Cancel);

        // Assert
        info.Method.Should().Be(PlayMethod.Transcode);
        info.Quality.Should().NotBeNullOrWhiteSpace();
        info.TargetBitrateBps.Should().BePositive();
        info.Reasons.Should().Contain(PlaybackReasons.VideoResolutionNotSupported);
        startedAt.Should().Be(4);
        BoxTypes(first).Should().Contain("moof");
        session.RunStart.Should().Be(0);
    }

    /// <summary>
    /// Verifies a one-step jump far ahead (seek bar drag, chapter): a session started at 0 is asked for segment 4 at once, more
    /// than <c>MaxSegmentsAhead</c> (here 1) past what it has written, so FFmpeg starts again at segment 4 and the segment is sent.
    /// </summary>
    [Fact]
    public async Task Transcode_SeekFarAhead_RestartsAtTheSegment()
    {
        // Arrange
        await using var world = await StartAsync("--Stratos:Hls:MaxSegmentsAhead=1");
        var item = await AddFilmAsync(world);
        var small = _mp4Only with { DirectPlay = [], MaxHeight = 180 };

        // Act
        var info = await PlaybackInfoAsync(world, item, small);
        var session = world.Services.GetRequiredService<HlsSessionManager>().Find(info.SessionId!.Value)!;
        var startedAt = session.RunStart;
        using var client = new HttpClient();
        var master = await client.GetStringAsync(info.StreamUrl, Cancel);
        var mediaUrl = new Uri(new Uri(info.StreamUrl), master.Split('\n').First(line => line.StartsWith("main/", StringComparison.Ordinal)));
        var media = await client.GetStringAsync(mediaUrl, Cancel);
        var last = await client.GetByteArrayAsync(new Uri(mediaUrl, SegmentUris(media)[4]), Cancel);

        // Assert
        info.Method.Should().Be(PlayMethod.Transcode);
        startedAt.Should().Be(0);
        BoxTypes(last).Should().Contain("moof");
        session.RunStart.Should().Be(4);
    }

    /// <summary>
    /// Verifies the stop endpoint: another device cannot stop the session, its own device can; afterwards the files are gone
    /// and the playlist is a 404.
    /// </summary>
    [Fact]
    public async Task Stop_OwnDevice_DeletesTheSession()
    {
        // Arrange
        await using var world = await StartAsync();
        var item = await AddFilmAsync(world);
        var info = await PlaybackInfoAsync(world, item, _mp4Only);
        var manager = world.Services.GetRequiredService<HlsSessionManager>();
        var directory = manager.Find(info.SessionId!.Value)!.WorkDirectory;
        using var other = world.WithToken(await world.GuestAsync());

        // Act
        using var foreign = await other.DeleteAsync($"/api/v1/sessions/{info.SessionId}", Cancel);
        using var own = await world.Client.DeleteAsync($"/api/v1/sessions/{info.SessionId}", Cancel);
        using var after = await new HttpClient().GetAsync(info.StreamUrl, Cancel);

        // Assert
        foreign.StatusCode.Should().Be(HttpStatusCode.NotFound);
        own.StatusCode.Should().Be(HttpStatusCode.NoContent);
        after.StatusCode.Should().Be(HttpStatusCode.NotFound);
        Directory.Exists(directory).Should().BeFalse();
        manager.Count.Should().Be(0);
    }

    /// <summary>
    /// Verifies the idle reaper and the clean-up at start: a session without requests for longer than the timeout is
    /// stopped, and a directory no session owns is deleted.
    /// </summary>
    [Fact]
    public async Task Reaper_IdleSessionAndOrphanDirectory_AreDeleted()
    {
        // Arrange
        await using var world = await StartAsync();
        var item = await AddFilmAsync(world);
        var info = await PlaybackInfoAsync(world, item, _mp4Only);
        var manager = world.Services.GetRequiredService<HlsSessionManager>();
        var orphan = Path.Combine(manager.RootDirectory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(orphan);

        // Act
        world.Clock.Advance(TimeSpan.FromSeconds(61));
        var stopped = await manager.ReapIdleAsync(TestContext.Current.CancellationToken);
        manager.DeleteOrphans();

        // Assert
        stopped.Should().Be(1);
        manager.Find(info.SessionId!.Value).Should().BeNull();
        Directory.Exists(orphan).Should().BeFalse();
    }

    /// <summary>
    /// Verifies the shutdown rule (D-40): with the host's token already cancelled, the sweep stops no further session and
    /// a stop is not started; the sessions stay for the manager's disposal to end.
    /// </summary>
    [Fact]
    public async Task ReapIdleAndStop_CancelledToken_StartNothing()
    {
        // Arrange
        await using var world = await StartAsync();
        var item = await AddFilmAsync(world);
        var info = await PlaybackInfoAsync(world, item, _mp4Only);
        var manager = world.Services.GetRequiredService<HlsSessionManager>();
        world.Clock.Advance(TimeSpan.FromSeconds(61));
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        // Act
        var sweep = () => manager.ReapIdleAsync(cancelled.Token);
        var stop = () => manager.StopAsync(info.SessionId!.Value, cancelled.Token);

        // Assert
        await sweep.Should().ThrowAsync<OperationCanceledException>();
        await stop.Should().ThrowAsync<OperationCanceledException>();
        manager.Find(info.SessionId!.Value).Should().NotBeNull();
    }

    /// <summary>
    /// Verifies the acceptance of STR-03: 100 sessions started and stopped one after the other leave no session, no
    /// directory, and no FFmpeg process that writes into the server's transcode directory.
    /// </summary>
    [Fact]
    public async Task StartStop_HundredCycles_LeaveNoFfmpegProcess()
    {
        // Arrange
        await using var world = await StartAsync();
        var item = await AddFilmAsync(world);
        var manager = world.Services.GetRequiredService<HlsSessionManager>();

        // Act
        for (var cycle = 0; cycle < 100; cycle++)
        {
            var info = await PlaybackInfoAsync(world, item, _mp4Only);
            (await manager.StopAsync(info.SessionId!.Value, TestContext.Current.CancellationToken)).Should().BeTrue();
        }

        // Assert
        manager.Count.Should().Be(0);
        Directory.EnumerateFileSystemEntries(manager.RootDirectory).Should().BeEmpty();
        FfmpegProcessesWritingInto(manager.RootDirectory).Should().BeEmpty();
    }

    /// <summary>
    /// Verifies the non-local root (FFmpeg reads it through the loopback input, NSRC-04) and the failure path: the file is
    /// not media, so FFmpeg fails and the segment is a 500 <c>playback.transcodeFailed</c>, not a wait without end.
    /// </summary>
    [Fact]
    public async Task Segment_FfmpegFailsOnARemoteFile_Returns500()
    {
        // Arrange
        await using var world = await StartAsync();
        MediaStream[] streams =
        [
            MediaStream.Create(0, MediaStreamKind.Video, "h264", width: 320, height: 240, isDefault: true).Value,
            MediaStream.Create(1, MediaStreamKind.Audio, "ac3", channels: 2, isDefault: true).Value,
        ];
        (await world.Services.GetRequiredService<IMediaItemRepository>().ReplaceStreamsAsync(world.RemoteFilm.Id, streams, Cancel)).IsSuccess.Should().BeTrue();
        var info = await PlaybackInfoAsync(world, world.RemoteFilm.Id, _mp4Only);
        using var client = new HttpClient();
        var master = await client.GetStringAsync(info.StreamUrl, Cancel);
        var mediaUrl = new Uri(new Uri(info.StreamUrl), master.Split('\n').First(line => line.StartsWith("main/", StringComparison.Ordinal)));
        var media = await client.GetStringAsync(mediaUrl, Cancel);

        // Act
        using var segment = await client.GetAsync(new Uri(mediaUrl, SegmentUris(media)[0]), Cancel);

        // Assert
        info.Method.Should().Be(PlayMethod.DirectStream);
        segment.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        (await segment.Content.ReadAsStringAsync(Cancel)).Should().Contain("playback.transcodeFailed");
    }

    /// <summary>
    /// Verifies SUB-03.2: the master playlist of a session offers the item's text subtitles as WebVTT renditions, the rendition's
    /// playlist points at the subtitle endpoint with the token, and that file is WebVTT.
    /// </summary>
    [Fact]
    public async Task DirectStream_ItemWithSubtitles_OffersWebVttRenditions()
    {
        // Arrange
        await using var world = await StartAsync();
        var item = await AddFilmAsync(world);
        var sidecar = "Gamma (2003)/Gamma (2003).hr.srt";
        var srt = "1\n00:00:01,000 --> 00:00:02,000\nDobro jutro\n";
        await File.WriteAllTextAsync(Path.Combine(_folder, sidecar), srt, Cancel);
        var file = new ExternalSubtitle(item, sidecar, "subrip", "hrv", "Hrvatski", false, false, true, srt.Length, world.Clock.GetUtcNow());
        await world.Services.GetRequiredService<IExternalSubtitleStore>().ReplaceAsync(item, [file], Cancel);

        // Act
        var info = await PlaybackInfoAsync(world, item, _mp4Only);
        using var client = new HttpClient();
        var master = await client.GetStringAsync(info.StreamUrl, Cancel);
        var rendition = master.Split('\n').Single(line => line.StartsWith("#EXT-X-MEDIA:TYPE=SUBTITLES", StringComparison.Ordinal));
        var playlistUrl = new Uri(new Uri(info.StreamUrl), Regex.Match(rendition, "URI=\"([^\"]+)\"").Groups[1].Value);
        var playlist = await client.GetStringAsync(playlistUrl, Cancel);
        var vttUrl = new Uri(playlistUrl, playlist.Split('\n').First(line => line.Contains(".vtt", StringComparison.Ordinal)));
        var vtt = await client.GetStringAsync(vttUrl, Cancel);

        // Assert
        rendition.Should().Contain("NAME=\"Hrvatski\"").And.Contain("LANGUAGE=\"hrv\"").And.Contain("DEFAULT=YES");
        master.Should().Contain(",SUBTITLES=\"subs\"");
        playlist.Should().Contain("#EXT-X-ENDLIST").And.Contain("#EXTINF:30.000,");
        vttUrl.AbsolutePath.Should().EndWith("/subtitles/2.vtt");
        vtt.Should().StartWith("WEBVTT").And.Contain("Dobro jutro");
    }

    private async Task<StreamWorld> StartAsync(params string[] extraArgs)
    {
        Assert.SkipUnless(TestFfmpeg.IsInstalled, TestFfmpeg.Missing);
        return await StreamWorld.StartAsync(_folder, null, [.. _hostArgs, .. extraArgs]);
    }

    private async Task<Guid> AddFilmAsync(StreamWorld world)
    {
        var relative = Path.Combine("Gamma (2003)", "Gamma (2003).mkv");
        var path = Path.Combine(_folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await TestFfmpeg.MakeFilmAsync(path, DurationMs, Cancel);

        var item = MediaItem.Create(
            Guid.CreateVersion7(), world.LocalLibrary.Id, ItemKind.Movie, "Gamma", world.Clock.GetUtcNow(),
            rootId: world.LocalLibrary.Roots[0].Id, path: relative.Replace('\\', '/'), durationMs: DurationMs).Value;
        var items = world.Services.GetRequiredService<IMediaItemRepository>();
        (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        MediaStream[] streams =
        [
            MediaStream.Create(0, MediaStreamKind.Video, "h264", width: 320, height: 240, level: 30, bitDepth: 8, frameRate: 25, hdr: HdrFormat.Sdr, isDefault: true).Value,
            MediaStream.Create(1, MediaStreamKind.Audio, "ac3", channels: 2, isDefault: true).Value,
        ];
        (await items.ReplaceStreamsAsync(item.Id, streams, Cancel)).IsSuccess.Should().BeTrue();
        return item.Id;
    }

    private static async Task<PlaybackInfoResponse> PlaybackInfoAsync(StreamWorld world, Guid itemId, DeviceProfileDto profile, long? startPositionMs = null, long? maxBitrate = null)
    {
        using var response = await world.Client.PostAsJsonAsync(
            $"/api/v1/items/{itemId}/playback-info", new PlaybackInfoRequest(profile, StartPositionMs: startPositionMs, MaxBitrate: maxBitrate), StratosJson.Options, Cancel);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Cancel));
        return (await response.Content.ReadFromJsonAsync<PlaybackInfoResponse>(StratosJson.Options, Cancel))!;
    }

    private static List<string> SegmentUris(string playlist) =>
        [.. playlist.Split('\n').Where(line => line.StartsWith("segment-", StringComparison.Ordinal))];

    /// <summary>The top-level box types of an MP4 fragment, in order.</summary>
    private static List<string> BoxTypes(byte[] data)
    {
        var types = new List<string>();
        for (var offset = 0; offset + 8 <= data.Length;)
        {
            var size = (data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3];
            types.Add(System.Text.Encoding.ASCII.GetString(data, offset + 4, 4));
            if (size < 8)
            {
                break;
            }

            offset += size;
        }

        return types;
    }

    /// <summary>The FFmpeg processes whose command line names the directory (Linux: /proc; elsewhere nothing is found).</summary>
    private static List<int> FfmpegProcessesWritingInto(string directory)
    {
        var found = new List<int>();
        if (!OperatingSystem.IsLinux())
        {
            return found;
        }

        foreach (var process in Process.GetProcessesByName("ffmpeg"))
        {
            try
            {
                var commandLine = File.ReadAllText($"/proc/{process.Id}/cmdline").Replace('\0', ' ');
                if (commandLine.Contains(directory, StringComparison.Ordinal))
                {
                    found.Add(process.Id);
                }
            }
            catch (IOException)
            {
                // The process ended meanwhile.
            }
            finally
            {
                process.Dispose();
            }
        }

        return found;
    }

    [GeneratedRegex("#EXT-X-MAP:URI=\"([^\"]+)\"")]
    private static partial Regex MapUri();
}
