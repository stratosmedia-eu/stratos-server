// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Items;
using Stratos.Core.Jobs;
using Stratos.Core.Streaming;
using Stratos.Core.Streaming.Profiles;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Probing;
using Stratos.MediaServer.Streaming;
using Stratos.MediaServer.Tests.Auth;
using Stratos.MediaServer.Tests.Plugins;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Playback;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Streaming;

/// <summary>
/// A video bitrate the probe could not tell (ENG-04), in a started host: the first playback queues the measurement, the job
/// stores the rate, a file that cannot be measured is marked after the last attempt, and both playback-info routes ask.
/// </summary>
public sealed class VideoBitrateMeasurementTests : IDisposable
{
    private const int FilmSeconds = 120;

    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(60);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-bitrate-tests-{Guid.NewGuid():N}");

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
    /// Verifies the acceptance: a Matroska file with two video streams and no <c>BPS</c> tags is probed without a video
    /// bitrate; after its first playback-info the first video stream has a rate within 10 % of the true one, and a second
    /// playback-info shows it and queues no second job.
    /// </summary>
    [Fact]
    public async Task PlaybackInfo_TwoVideoStreamsWithoutRates_StoresAMeasuredRateOnce()
    {
        Assert.SkipUnless(TestFfmpeg.IsInstalled, TestFfmpeg.Missing);

        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var film = Path.Combine(_folder, "Alpha (2001)", "Alpha (2001).mkv");
        await MakeTwoVideoFilmAsync(film);
        var items = world.Services.GetRequiredService<IMediaItemRepository>();
        var probed = (await world.Services.GetRequiredService<IMediaProber>().ProbeAsync(MediaInput.FromFile(film), Cancel)).Value;
        probed.StoredStreams.Where(stream => stream.Kind == MediaStreamKind.Video).Select(stream => stream.Bitrate)
            .Should().Equal([null, null], "the file states no video rate");
        (await items.ReplaceStreamsAsync(world.LocalFilm.Id, probed.StoredStreams, Cancel)).IsSuccess.Should().BeTrue();
        (await items.UpdateAsync(world.LocalFilm.WithDuration(probed.DurationMs!.Value).Value, Cancel)).IsSuccess.Should().BeTrue();
        var truth = await FirstVideoBytesAsync(film) * 8 / FilmSeconds;

        // Act
        var first = await PlayAsync(world);
        var stored = await WaitForBitrateAsync(items, world.LocalFilm.Id);
        var second = await PlayAsync(world);

        // Assert
        first.Streams.First(stream => stream.Kind == MediaStreamKind.Video).Bitrate.Should().BeNull("the first answer does not wait");
        stored.Should().BeInRange(truth * 9 / 10, truth * 11 / 10);
        second.Streams.First(stream => stream.Kind == MediaStreamKind.Video).Bitrate.Should().Be(stored);
        (await items.GetStreamsAsync(world.LocalFilm.Id, Cancel)).Where(stream => stream.Kind == MediaStreamKind.Video).Skip(1)
            .Should().OnlyContain(stream => stream.Bitrate == null, "only the stream the decision uses is measured");
        (await MeasureJobsAsync(world.Services)).Should().ContainSingle();
    }

    /// <summary>
    /// Verifies a file that cannot be measured: an attempt before the last asks for another and marks nothing; the last one
    /// fails the job and marks the file's version, so the next playback asks no more.
    /// </summary>
    [Fact]
    public async Task RunAsync_FileThatCannotBeMeasured_IsMarkedOnlyAfterTheLastAttempt()
    {
        Assert.SkipUnless(TestFfmpeg.IsInstalled, TestFfmpeg.Missing);

        // Arrange: the world's film is a pattern of bytes, which ffprobe cannot read.
        await using var world = await StreamWorld.StartAsync(_folder);
        await SetVideoAsync(world.Services, world.LocalFilm.Id, bitrate: null);
        await using var scope = world.Services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetServices<IBackgroundJobHandler>().OfType<VideoBitrateJobHandler>().Single();
        var store = scope.ServiceProvider.GetRequiredService<IVideoBitrateStore>();

        // Act
        var early = await handler.RunAsync(Context(world.LocalFilm.Id, attempt: 1), Cancel);
        var waitingAfterEarly = await store.GetUnmeasuredVersionAsync(world.LocalFilm.Id, Cancel);
        var last = await handler.RunAsync(Context(world.LocalFilm.Id, attempt: handler.MaxAttempts), Cancel);
        var waitingAfterLast = await store.GetUnmeasuredVersionAsync(world.LocalFilm.Id, Cancel);
        await PlayAsync(world);

        // Assert
        early.Succeeded.Should().BeFalse();
        early.Retry.Should().BeTrue();
        waitingAfterEarly.Should().NotBeNull();
        last.Succeeded.Should().BeFalse();
        last.Retry.Should().BeFalse();
        waitingAfterLast.Should().BeNull();
        (await MeasureJobsAsync(world.Services)).Should().BeEmpty();
    }

    /// <summary>Verifies that a playback of a file whose video states its rate queues nothing.</summary>
    [Fact]
    public async Task PlaybackInfo_VideoWithAStatedRate_QueuesNothing()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        await SetVideoAsync(world.Services, world.LocalFilm.Id, bitrate: 5_000_000);

        // Act
        await PlayAsync(world);

        // Assert
        (await MeasureJobsAsync(world.Services)).Should().BeEmpty();
    }

    /// <summary>Verifies that the Jellyfin apps' PlaybackInfo asks for the measurement too.</summary>
    [Fact]
    public async Task CompatPlaybackInfo_VideoWithoutARate_QueuesTheMeasurement()
    {
        // Arrange
        await using var world = await CompatPlaybackTests.CompatWorld.StartAsync(_folder);
        await SetVideoAsync(world.Streams.Services, world.Streams.LocalFilm.Id, bitrate: null);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);

        // Act
        using var response = await world.SendAsync(HttpMethod.Get, $"/Items/{world.Streams.LocalFilm.Id:N}/PlaybackInfo", token);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await MeasureJobsAsync(world.Streams.Services)).Should().ContainSingle().Which.ItemId.Should().Be(world.Streams.LocalFilm.Id);
    }

    private static BackgroundJobContext Context(Guid itemId, int attempt) =>
        new(Guid.CreateVersion7(), VideoBitrateRequest.JobKind, itemId, null, attempt, new Progress<double>());

    private static async Task SetVideoAsync(IServiceProvider services, Guid itemId, long? bitrate)
    {
        var video = MediaStream.Create(0, MediaStreamKind.Video, "h264", bitrate: bitrate, width: 1920, height: 1080).Value;
        var audio = MediaStream.Create(1, MediaStreamKind.Audio, "aac", channels: 2, isDefault: true).Value;
        (await services.GetRequiredService<IMediaItemRepository>().ReplaceStreamsAsync(itemId, [video, audio], Cancel)).IsSuccess.Should().BeTrue();
    }

    private static async Task<PlaybackInfoResponse> PlayAsync(StreamWorld world)
    {
        using var response = await world.Client.PostAsJsonAsync(
            $"/api/v1/items/{world.LocalFilm.Id}/playback-info", new PlaybackInfoRequest(SamsungTizenProfile.Profile), StratosJson.Options, Cancel);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<PlaybackInfoResponse>(StratosJson.Options, Cancel))!;
    }

    private static async Task<IReadOnlyList<BackgroundJob>> MeasureJobsAsync(IServiceProvider services)
    {
        var (jobs, _) = await services.GetRequiredService<IBackgroundJobStore>().ListAsync(null, new PageRequest(PageSize: 100), Cancel);
        return [.. jobs.Where(job => job.Kind == VideoBitrateRequest.JobKind)];
    }

    private static async Task<long> WaitForBitrateAsync(IMediaItemRepository items, Guid itemId)
    {
        var waited = Stopwatch.StartNew();
        while (waited.Elapsed < _patience)
        {
            if ((await items.GetStreamsAsync(itemId, Cancel)).First(stream => stream.Kind == MediaStreamKind.Video).Bitrate is { } bitrate)
            {
                return bitrate;
            }

            await Task.Delay(100, Cancel);
        }

        throw new TimeoutException("No video bitrate was stored.");
    }

    // Two H.264 streams of different sizes and rates beside AC-3; FFmpeg's Matroska writer puts no BPS tags in.
    private static async Task MakeTwoVideoFilmAsync(string path)
    {
        await RunAsync(
            "ffmpeg",
            "-v", "error", "-y",
            "-f", "lavfi", "-i", "testsrc2=size=320x240:rate=10",
            "-f", "lavfi", "-i", "testsrc=size=160x120:rate=10",
            "-f", "lavfi", "-i", "sine=frequency=440",
            "-t", FilmSeconds.ToString(CultureInfo.InvariantCulture),
            "-map", "0:v", "-map", "1:v", "-map", "2:a",
            "-c:v", "libx264", "-preset", "ultrafast", "-g", "50", "-c:a", "ac3", "-ac", "2", path);
    }

    // The true size of the first video stream: the sum of all its packets.
    private static async Task<long> FirstVideoBytesAsync(string path)
    {
        var output = await RunAsync("ffprobe", "-v", "error", "-select_streams", "v:0", "-show_entries", "packet=size", "-of", "default=nw=1:nk=1", path);
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Sum(line => long.Parse(line, CultureInfo.InvariantCulture));
    }

    private static async Task<string> RunAsync(string program, params string[] arguments)
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(Cancel);
        var errors = process.StandardError.ReadToEndAsync(Cancel);
        await process.WaitForExitAsync(Cancel);
        process.ExitCode.Should().Be(0, await errors);
        return await output;
    }
}
