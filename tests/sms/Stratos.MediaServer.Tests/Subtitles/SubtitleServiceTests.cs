// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.Core.Events;
using Stratos.Core.Items;
using Stratos.Core.Subtitles;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Subtitles;
using Stratos.MediaServer.Tests.Streaming;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk;
using Stratos.Sdk.Jobs;
using Stratos.Sdk.Playback;

namespace Stratos.MediaServer.Tests.Subtitles;

/// <summary>Tests for the subtitle service (SUB-02) in a started host: sidecars, embedded tracks, pictures, the cache.</summary>
public sealed class SubtitleServiceTests : IDisposable
{
    private const string Croatian = "Dobro jutro, čovječe! Šuma žubori.";

    private static readonly DateTimeOffset _modified = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Directory.CreateTempSubdirectory("stratos-subtitle-tests-").FullName;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>Verifies the acceptance: a Windows-1250 SubRip file with č, š and ž is delivered as correct WebVTT, and the second request is served from the cache.</summary>
    [Fact]
    public async Task GetAsync_Windows1250SidecarAsWebVtt_KeepsTheCroatianLetters()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var srt = Encoding.GetEncoding(1250).GetBytes($"1\r\n00:00:01,000 --> 00:00:02,500\r\n{Croatian}\r\n");
        var item = await AddItemWithSidecarAsync(world, "Gamma.hr.srt", srt, "subrip", "hrv");
        var service = world.Services.GetRequiredService<ISubtitleService>();

        // Act
        var first = await service.GetAsync(item.Id, 0, SubtitleFormat.WebVtt, Cancel);
        File.Delete(Path.Combine(_folder, "Gamma", "Gamma.hr.srt"));
        var second = await service.GetAsync(item.Id, 0, SubtitleFormat.WebVtt, Cancel);

        // Assert
        first.IsSuccess.Should().BeTrue(first.IsFailure ? first.Error.Code : null);
        Encoding.UTF8.GetString(first.Value.Content).Should().Be($"WEBVTT\n\n00:00:01.000 --> 00:00:02.500\n{Croatian}\n");
        first.Value.Format.Should().Be(SubtitleFormat.WebVtt);
        second.IsSuccess.Should().BeTrue("the converted file is cached");
        second.Value.Content.Should().Equal(first.Value.Content);
    }

    /// <summary>Verifies that a SubRip sidecar is delivered as SubRip in UTF-8, ASS is passed through unchanged, and a track that does not exist is NotFound.</summary>
    [Fact]
    public async Task GetAsync_SubRipAsSubRipAndAssAsAss_ArePassedThrough()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var srt = Encoding.GetEncoding(1250).GetBytes($"1\n00:00:01,000 --> 00:00:02,000\n{Croatian}\n");
        var ass = new UTF8Encoding(true).GetBytes($"[Script Info]\nScriptType: v4.00+\n\n[Events]\nFormat: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\nDialogue: 0,0:00:01.00,0:00:02.00,Default,,0,0,0,,{Croatian}\n");
        var item = await AddItemWithSidecarAsync(world, "Gamma.hr.srt", srt, "subrip", "hrv");
        var service = world.Services.GetRequiredService<ISubtitleService>();
        await AddSidecarAsync(world, item, "Gamma.en.ass", ass, "ass", "eng", otherFiles: [("Gamma.hr.srt", "subrip", "hrv")]);

        // Act: the sidecars are numbered in path order, so Gamma.en.ass is track 0 and Gamma.hr.srt is track 1; each is asked for in
        // its own format, which needs no FFmpeg (asking for the other format would run it).
        var asSrt = await service.GetAsync(item.Id, 1, SubtitleFormat.SubRip, Cancel);
        var asAss = await service.GetAsync(item.Id, 0, SubtitleFormat.Ass, Cancel);
        var missing = await service.GetAsync(item.Id, 9, SubtitleFormat.WebVtt, Cancel);

        // Assert
        Encoding.UTF8.GetString(asSrt.Value.Content).Should().Contain(Croatian).And.StartWith("1\n00:00:01,000");
        var assText = Encoding.UTF8.GetString(asAss.Value.Content);
        assText.Should().Contain(Croatian).And.StartWith("[Script Info]");
        missing.IsFailure.Should().BeTrue();
        missing.Error.Code.Should().Be("subtitle.notFound");
    }

    /// <summary>
    /// Verifies that one track is converted by one request at a time (SEC-R5, L2): when the first request fails while a
    /// second waits, the second converts, and a third that arrives meanwhile waits for it and then reads its result from
    /// the cache, instead of working on the same files beside it.
    /// </summary>
    [Fact]
    public async Task GetAsync_ThirdRequestWhileSecondConverts_WaitsForIt()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        const string Sidecar = "Beta (2002)/Beta (2002).hr.srt";
        var srt = Encoding.UTF8.GetBytes($"1\n00:00:01,000 --> 00:00:02,000\n{Croatian}\n");
        world.Remote.Add(Sidecar, srt);
        var file = new ExternalSubtitle(world.RemoteFilm.Id, Sidecar, "subrip", "hrv", null, false, false, false, srt.Length, _modified);
        await world.Services.GetRequiredService<IExternalSubtitleStore>().ReplaceAsync(world.RemoteFilm.Id, [file], Cancel);
        var service = world.Services.GetRequiredService<ISubtitleService>();
        var firstMayEnd = new TaskCompletionSource();
        var secondMayEnd = new TaskCompletionSource();
        var opened = new SemaphoreSlim(0);
        int calls = 0, active = 0, mostActive = 0;
        world.Remote.BeforeOpen = async path =>
        {
            var call = Interlocked.Increment(ref calls);
            var now = Interlocked.Increment(ref active);
            InterlockedMax(ref mostActive, now);
            opened.Release();
            try
            {
                if (call == 1)
                {
                    await firstMayEnd.Task;
                    return Stratos.Core.Storage.StorageErrors.Offline("The first read fails.");
                }

                if (call == 2)
                {
                    await secondMayEnd.Task;
                }

                return null;
            }
            finally
            {
                Interlocked.Decrement(ref active);
            }
        };

        // Act
        var first = service.GetAsync(world.RemoteFilm.Id, 0, SubtitleFormat.SubRip, Cancel);
        (await opened.WaitAsync(Timeout, Cancel)).Should().BeTrue("the first request reads the file");
        var second = service.GetAsync(world.RemoteFilm.Id, 0, SubtitleFormat.SubRip, Cancel);
        await Task.Delay(500, Cancel);
        firstMayEnd.SetResult();
        (await opened.WaitAsync(Timeout, Cancel)).Should().BeTrue("the second request reads the file after the first failed");
        var third = service.GetAsync(world.RemoteFilm.Id, 0, SubtitleFormat.SubRip, Cancel);
        var thirdRead = await opened.WaitAsync(TimeSpan.FromSeconds(1), Cancel);
        secondMayEnd.SetResult();

        // Assert
        (await first).IsFailure.Should().BeTrue();
        (await second).IsSuccess.Should().BeTrue();
        (await third).Value.Content.Should().Equal((await second).Value.Content);
        thirdRead.Should().BeFalse("the third request waits for the second and reads the cache");
        mostActive.Should().Be(1);
    }

    /// <summary>Verifies that picture subtitles, embedded or in a <c>.sup</c> file, are refused with NeedsBurnIn and flagged in the track list.</summary>
    [Fact]
    public async Task GetAsync_PictureSubtitles_NeedBurnIn()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var item = await AddItemWithSidecarAsync(world, "Gamma.en.sup", [0x50, 0x47, 0], "hdmv_pgs_subtitle", "eng");
        await world.Services.GetRequiredService<IMediaItemRepository>().ReplaceStreamsAsync(
            item.Id,
            [
                MediaStream.Create(0, MediaStreamKind.Video, "h264", width: 320, height: 240).Value,
                MediaStream.Create(1, MediaStreamKind.Subtitle, "dvd_subtitle", language: "eng").Value,
            ],
            Cancel);
        var service = world.Services.GetRequiredService<ISubtitleService>();

        // Act
        var embedded = await service.GetAsync(item.Id, 1, SubtitleFormat.WebVtt, Cancel);
        var external = await service.GetAsync(item.Id, 2, SubtitleFormat.WebVtt, Cancel);
        var detail = await world.Client.GetFromJsonAsync<Stratos.Sdk.Items.MediaItemDetailDto>($"/api/v1/items/{item.Id}", Stratos.Sdk.Serialization.StratosJson.Options, Cancel);

        // Assert
        embedded.Error.Code.Should().Be("subtitle.needsBurnIn");
        external.Error.Code.Should().Be("subtitle.needsBurnIn");
        detail!.Streams.Where(stream => stream.Kind == MediaStreamKind.Subtitle).Select(stream => (stream.Index, stream.IsExternal, stream.NeedsBurnIn))
            .Should().Equal((1, false, true), (2, true, true));
    }

    /// <summary>Verifies with a real FFmpeg that an ASS sidecar becomes WebVTT and an embedded SubRip track of a Matroska file is extracted as WebVTT.</summary>
    [Fact]
    public async Task GetAsync_AssSidecarAndEmbeddedTrack_AreConvertedByFfmpeg()
    {
        // Arrange
        Assert.SkipUnless(TestFfmpeg.IsInstalled, TestFfmpeg.Missing);
        await using var world = await StreamWorld.StartAsync(_folder);
        var ass = Encoding.UTF8.GetBytes($"[Script Info]\nScriptType: v4.00+\n\n[V4+ Styles]\nFormat: Name, Fontname, Fontsize\nStyle: Default,Arial,20\n\n[Events]\nFormat: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\nDialogue: 0,0:00:01.00,0:00:02.00,Default,,0,0,0,,{Croatian}\n");
        var item = await AddItemWithSidecarAsync(world, "Gamma.en.ass", ass, "ass", "eng");
        var film = Path.Combine(_folder, "Gamma", "Gamma.mkv");
        await MuxSubtitleAsync(film, $"1\n00:00:01,000 --> 00:00:02,000\n{Croatian}\n");
        var items = world.Services.GetRequiredService<IMediaItemRepository>();
        await items.ReplaceStreamsAsync(
            item.Id,
            [
                MediaStream.Create(0, MediaStreamKind.Video, "h264", width: 320, height: 240).Value,
                MediaStream.Create(1, MediaStreamKind.Audio, "ac3", channels: 2).Value,
                MediaStream.Create(2, MediaStreamKind.Subtitle, "subrip", language: "hrv").Value,
            ],
            Cancel);
        var service = world.Services.GetRequiredService<ISubtitleService>();

        // Act
        var embedded = await service.GetAsync(item.Id, 2, SubtitleFormat.WebVtt, Cancel);
        var sidecar = await service.GetAsync(item.Id, 3, SubtitleFormat.WebVtt, Cancel);

        // Assert
        embedded.IsSuccess.Should().BeTrue(embedded.IsFailure ? embedded.Error.Code : null);
        Encoding.UTF8.GetString(embedded.Value.Content).Should().StartWith("WEBVTT").And.Contain(Croatian);
        sidecar.IsSuccess.Should().BeTrue(sidecar.IsFailure ? sidecar.Error.Code : null);
        Encoding.UTF8.GetString(sidecar.Value.Content).Should().StartWith("WEBVTT").And.Contain(Croatian);
    }

    /// <summary>Verifies with a real FFmpeg that an embedded <c>mov_text</c> track of an MP4 file (what AVPlay on a TV cannot show, TVW-14) is delivered as WebVTT.</summary>
    [Fact]
    public async Task GetAsync_EmbeddedMovTextOfMp4_IsDeliveredAsWebVtt()
    {
        // Arrange
        Assert.SkipUnless(TestFfmpeg.IsInstalled, TestFfmpeg.Missing);
        await using var world = await StreamWorld.StartAsync(_folder);
        var item = await AddItemWithSidecarAsync(world, "Gamma.en.ass", Encoding.UTF8.GetBytes("[Script Info]\n"), "ass", "eng");
        await MuxSubtitleAsync(Path.Combine(_folder, "Gamma", "Gamma.mkv"), $"1\n00:00:01,000 --> 00:00:02,000\n<i>{Croatian}</i>\n", "mov_text");
        var items = world.Services.GetRequiredService<IMediaItemRepository>();
        await items.ReplaceStreamsAsync(
            item.Id,
            [
                MediaStream.Create(0, MediaStreamKind.Video, "h264", width: 320, height: 240).Value,
                MediaStream.Create(1, MediaStreamKind.Audio, "ac3", channels: 2).Value,
                MediaStream.Create(2, MediaStreamKind.Subtitle, "mov_text", language: "hrv").Value,
            ],
            Cancel);
        var service = world.Services.GetRequiredService<ISubtitleService>();

        // Act
        var result = await service.GetAsync(item.Id, 2, SubtitleFormat.WebVtt, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.Code : null);
        Encoding.UTF8.GetString(result.Value.Content).Should().StartWith("WEBVTT").And.Contain(Croatian);
    }

    /// <summary>Verifies (SUB-02, one pass) that the first request for an embedded text track writes every text track of the item in one run, so a second track is served from the cache.</summary>
    [Fact]
    public async Task GetAsync_EmbeddedTrack_WritesEveryTextTrackInOneRun()
    {
        // Arrange
        Assert.SkipUnless(TestFfmpeg.IsInstalled, TestFfmpeg.Missing);
        await using var world = await StreamWorld.StartAsync(_folder);
        var item = await AddItemWithSidecarAsync(world, "Gamma.en.ass", Encoding.UTF8.GetBytes("[Script Info]\n"), "ass", "eng");
        await MuxSubtitlesAsync(Path.Combine(_folder, "Gamma", "Gamma.mkv"), $"1\n00:00:01,000 --> 00:00:02,000\n{Croatian}\n", $"1\n00:00:01,000 --> 00:00:02,000\nGood morning\n");
        var items = world.Services.GetRequiredService<IMediaItemRepository>();
        await items.ReplaceStreamsAsync(
            item.Id,
            [
                MediaStream.Create(0, MediaStreamKind.Video, "h264", width: 320, height: 240).Value,
                MediaStream.Create(1, MediaStreamKind.Audio, "ac3", channels: 2).Value,
                MediaStream.Create(2, MediaStreamKind.Subtitle, "subrip", language: "hrv").Value,
                MediaStream.Create(3, MediaStreamKind.Subtitle, "subrip", language: "eng").Value,
            ],
            Cancel);
        var service = world.Services.GetRequiredService<ISubtitleService>();
        var cacheDirectory = Path.Combine(world.Services.GetRequiredService<IOptions<StratosOptions>>().Value.CacheDir, "subtitles", item.Id.ToString("N", System.Globalization.CultureInfo.InvariantCulture));

        // Act
        var first = await service.GetAsync(item.Id, 2, SubtitleFormat.WebVtt, Cancel);
        var filesAfterFirst = Directory.GetFiles(cacheDirectory, "*.vtt").ToDictionary(file => file, File.GetLastWriteTimeUtc);
        var second = await service.GetAsync(item.Id, 3, SubtitleFormat.WebVtt, Cancel);

        // Assert
        first.IsSuccess.Should().BeTrue(first.IsFailure ? first.Error.Code : null);
        Encoding.UTF8.GetString(first.Value.Content).Should().StartWith("WEBVTT").And.Contain(Croatian);
        filesAfterFirst.Should().HaveCount(2, "one run writes both embedded text tracks");
        second.IsSuccess.Should().BeTrue(second.IsFailure ? second.Error.Code : null);
        Encoding.UTF8.GetString(second.Value.Content).Should().StartWith("WEBVTT").And.Contain("Good morning");
        foreach (var (file, written) in filesAfterFirst)
        {
            File.GetLastWriteTimeUtc(file).Should().Be(written, "the second track is served from the cache, not converted again");
        }
    }

    /// <summary>Verifies (D6) that the background extraction writes every embedded text track of an item in one run, and that a second run finds them cached and converts nothing.</summary>
    [Fact]
    public async Task ExtractTextTracksAsync_TwoTextTracks_WritesBothAndSecondRunConvertsNothing()
    {
        // Arrange
        Assert.SkipUnless(TestFfmpeg.IsInstalled, TestFfmpeg.Missing);
        await using var world = await StreamWorld.StartAsync(_folder);
        var item = await AddItemWithSidecarAsync(world, "Gamma.en.ass", Encoding.UTF8.GetBytes("[Script Info]\n"), "ass", "eng");
        await MuxSubtitlesAsync(Path.Combine(_folder, "Gamma", "Gamma.mkv"), $"1\n00:00:01,000 --> 00:00:02,000\n{Croatian}\n", $"1\n00:00:01,000 --> 00:00:02,000\nGood morning\n");
        await world.Services.GetRequiredService<IMediaItemRepository>().ReplaceStreamsAsync(
            item.Id,
            [
                MediaStream.Create(0, MediaStreamKind.Video, "h264", width: 320, height: 240).Value,
                MediaStream.Create(1, MediaStreamKind.Audio, "ac3", channels: 2).Value,
                MediaStream.Create(2, MediaStreamKind.Subtitle, "subrip", language: "hrv").Value,
                MediaStream.Create(3, MediaStreamKind.Subtitle, "subrip", language: "eng").Value,
            ],
            Cancel);
        var subtitles = world.Services.GetRequiredService<SubtitleService>();
        var cacheDirectory = Path.Combine(world.Services.GetRequiredService<IOptions<StratosOptions>>().Value.CacheDir, "subtitles", item.Id.ToString("N", System.Globalization.CultureInfo.InvariantCulture));

        // Act
        var cachedBefore = await subtitles.EmbeddedTextCachedAsync(item.Id, SubtitleFormat.WebVtt, Cancel);
        var first = await subtitles.ExtractTextTracksAsync(item.Id, SubtitleFormat.WebVtt, Cancel);
        var filesAfterFirst = Directory.GetFiles(cacheDirectory, "*.vtt").ToDictionary(file => file, File.GetLastWriteTimeUtc);
        var cachedAfter = await subtitles.EmbeddedTextCachedAsync(item.Id, SubtitleFormat.WebVtt, Cancel);
        var second = await subtitles.ExtractTextTracksAsync(item.Id, SubtitleFormat.WebVtt, Cancel);

        // Assert
        cachedBefore.Should().BeFalse("nothing is extracted yet");
        first.IsSuccess.Should().BeTrue(first.IsFailure ? first.Error.Code : null);
        filesAfterFirst.Should().HaveCount(2, "one run writes both embedded text tracks");
        cachedAfter.Should().BeTrue();
        second.IsSuccess.Should().BeTrue();
        foreach (var (file, written) in filesAfterFirst)
        {
            File.GetLastWriteTimeUtc(file).Should().Be(written, "the second run converts nothing");
        }
    }

    /// <summary>Verifies (D6) that an item whose only subtitle tracks are pictures has no embedded text track to extract or wait for.</summary>
    [Fact]
    public async Task HasEmbeddedTextAsync_PictureTracksOnly_IsFalseAndEnqueuerQueuesNothing()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var item = await AddItemWithSidecarAsync(world, "Gamma.en.ass", Encoding.UTF8.GetBytes("[Script Info]\n"), "ass", "eng");
        await world.Services.GetRequiredService<IMediaItemRepository>().ReplaceStreamsAsync(
            item.Id,
            [
                MediaStream.Create(0, MediaStreamKind.Video, "h264", width: 320, height: 240).Value,
                MediaStream.Create(1, MediaStreamKind.Audio, "ac3", channels: 2).Value,
                MediaStream.Create(2, MediaStreamKind.Subtitle, "hdmv_pgs_subtitle", language: "hrv").Value,
            ],
            Cancel);
        var subtitles = world.Services.GetRequiredService<SubtitleService>();
        var queue = new RecordingJobQueue();
        var enqueuer = new SubtitleExtractEnqueuer(queue, subtitles);

        // Act
        var hasText = await subtitles.HasEmbeddedTextAsync(item.Id, Cancel);
        await enqueuer.HandleAsync(new ItemAdded(item.Id, Guid.Empty, ItemKind.Movie, _modified), Cancel);

        // Assert
        hasText.Should().BeFalse();
        queue.Requests.Should().BeEmpty();
    }

    /// <summary>Verifies (D6) that a film with an embedded text track is queued once as a low-priority <c>subtitles.extract</c> job.</summary>
    /// <param name="moviePart">Whether the embedded stream is in an extra file.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HandleAsync_VideoWithEmbeddedText_QueuesOneExtractJob(bool moviePart)
    {
        // Arrange
        Assert.SkipUnless(TestFfmpeg.IsInstalled, TestFfmpeg.Missing);
        await using var world = await StreamWorld.StartAsync(_folder);
        var items = world.Services.GetRequiredService<IMediaItemRepository>();
        var item = moviePart
            ? MediaItem.Create(Guid.CreateVersion7(), world.LocalLibrary.Id, ItemKind.MoviePart, "Film", _modified,
                world.LocalFilm.Id, rootId: world.LocalLibrary.Roots[0].Id, path: "Film-cd2.mkv").Value
            : world.LocalFilm;
        if (moviePart)
        {
            (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        }

        await items.ReplaceStreamsAsync(
            item.Id,
            [
                MediaStream.Create(0, MediaStreamKind.Video, "h264", width: 320, height: 240).Value,
                MediaStream.Create(1, MediaStreamKind.Audio, "ac3", channels: 2).Value,
                MediaStream.Create(2, MediaStreamKind.Subtitle, "subrip", language: "hrv").Value,
            ],
            Cancel);
        var queue = new RecordingJobQueue();
        var enqueuer = new SubtitleExtractEnqueuer(queue, world.Services.GetRequiredService<SubtitleService>());

        // Act
        await enqueuer.HandleAsync(new ItemUpdated(item.Id, item.LibraryId, item.Kind, _modified), Cancel);

        // Assert
        queue.Requests.Should().ContainSingle()
            .Which.Should().Match<BackgroundJobRequest>(request => request.Kind == SubtitleExtractJobHandler.JobKind && request.ItemId == item.Id && request.Priority == BackgroundJobPriority.Low);
    }

    /// <summary>Verifies that a sidecar which is a link to a file outside the library root is refused and its text never delivered (SUB-PATHGUARD).</summary>
    [Fact]
    public async Task GetAsync_SidecarLinkLeadsOutsideRoot_IsRefused()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var outside = Directory.CreateTempSubdirectory("stratos-subtitle-outside-").FullName;
        try
        {
            var secret = Path.Combine(outside, "secret.srt");
            await File.WriteAllTextAsync(secret, "1\n00:00:01,000 --> 00:00:02,000\nSECRET\n", Cancel);
            var item = await AddItemWithSidecarAsync(world, "Gamma.hr.srt", Encoding.UTF8.GetBytes("1\n00:00:01,000 --> 00:00:02,000\nx\n"), "subrip", "hrv");
            var link = Path.Combine(_folder, "Gamma", "Gamma.hr.srt");
            File.Delete(link);
            File.CreateSymbolicLink(link, secret);
            var service = world.Services.GetRequiredService<ISubtitleService>();

            // Act
            var result = await service.GetAsync(item.Id, 0, SubtitleFormat.SubRip, Cancel);

            // Assert
            result.IsFailure.Should().BeTrue();
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    private Task<MediaItem> AddItemWithSidecarAsync(StreamWorld world, string fileName, byte[] content, string codec, string language) =>
        AddItemAsync(world, fileName, content, codec, language);

    private async Task<MediaItem> AddItemAsync(StreamWorld world, string fileName, byte[] content, string codec, string language)
    {
        Directory.CreateDirectory(Path.Combine(_folder, "Gamma"));
        await File.WriteAllBytesAsync(Path.Combine(_folder, "Gamma", "Gamma.mkv"), [0, 0, 0, 0], Cancel);
        var item = await world.AddLocalItemAsync("Gamma", "Gamma/Gamma.mkv");
        await AddSidecarAsync(world, item, fileName, content, codec, language, otherFiles: []);
        return item;
    }

    private async Task AddSidecarAsync(StreamWorld world, MediaItem item, string fileName, byte[] content, string codec, string language, (string Name, string Codec, string Language)[] otherFiles)
    {
        await File.WriteAllBytesAsync(Path.Combine(_folder, "Gamma", fileName), content, Cancel);
        var store = world.Services.GetRequiredService<IExternalSubtitleStore>();
        var files = otherFiles
            .Select(other => new ExternalSubtitle(item.Id, "Gamma/" + other.Name, other.Codec, other.Language, null, false, false, false, new FileInfo(Path.Combine(_folder, "Gamma", other.Name)).Length, _modified))
            .Append(new ExternalSubtitle(item.Id, "Gamma/" + fileName, codec, language, null, false, false, false, content.Length, _modified))
            .OrderBy(file => file.Path, StringComparer.Ordinal)
            .ToArray();
        await store.ReplaceAsync(item.Id, files, Cancel);
    }

    // A small Matroska film with the subtitle muxed in as SubRip (stream 2).
    private async Task MuxSubtitleAsync(string film, string srt, string subtitleCodec = "subrip")
    {
        var subtitle = Path.Combine(_folder, "Gamma", "mux.srt");
        await File.WriteAllTextAsync(subtitle, srt, Cancel);
        var start = new ProcessStartInfo("ffmpeg") { UseShellExecute = false, RedirectStandardError = true };
        foreach (var argument in new[]
        {
            "-v", "error", "-y", "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=25", "-f", "lavfi", "-i", "sine=frequency=440", "-i", subtitle,
            "-t", "4", "-map", "0:v", "-map", "1:a", "-map", "2:s", "-c:v", "libx264", "-preset", "ultrafast", "-c:a", "ac3", "-ac", "2", "-c:s", subtitleCodec, "-f", subtitleCodec == "mov_text" ? "mp4" : "matroska", film,
        })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var errors = await process.StandardError.ReadToEndAsync(Cancel);
        await process.WaitForExitAsync(Cancel);
        process.ExitCode.Should().Be(0, errors);
        File.Delete(subtitle);
    }

    // A small Matroska film with one SubRip stream per text in <paramref name="srts"/>, from stream 2 on.
    private async Task MuxSubtitlesAsync(string film, params string[] srts)
    {
        var start = new ProcessStartInfo("ffmpeg") { UseShellExecute = false, RedirectStandardError = true };
        var subtitles = new List<string>();
        var arguments = new List<string> { "-v", "error", "-y", "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=25", "-f", "lavfi", "-i", "sine=frequency=440" };
        for (var index = 0; index < srts.Length; index++)
        {
            var subtitle = Path.Combine(_folder, "Gamma", $"mux-{index}.srt");
            await File.WriteAllTextAsync(subtitle, srts[index], Cancel);
            subtitles.Add(subtitle);
            arguments.AddRange(["-i", subtitle]);
        }

        arguments.AddRange(["-t", "4", "-map", "0:v", "-map", "1:a"]);
        for (var index = 0; index < srts.Length; index++)
        {
            arguments.AddRange(["-map", $"{index + 2}:s"]);
        }

        arguments.AddRange(["-c:v", "libx264", "-preset", "ultrafast", "-c:a", "ac3", "-ac", "2", "-c:s", "subrip", "-f", "matroska", film]);
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var errors = await process.StandardError.ReadToEndAsync(Cancel);
        await process.WaitForExitAsync(Cancel);
        process.ExitCode.Should().Be(0, errors);
        foreach (var subtitle in subtitles)
        {
            File.Delete(subtitle);
        }
    }

    // Records the jobs the enqueuer asks for.
    private sealed class RecordingJobQueue : IBackgroundJobQueue
    {
        public List<BackgroundJobRequest> Requests { get; } = [];

        public Task<Guid> EnqueueAsync(BackgroundJobRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult(Guid.NewGuid());
        }
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int seen;
        while (value > (seen = Volatile.Read(ref target)) && Interlocked.CompareExchange(ref target, value, seen) != seen)
        {
        }
    }
}
