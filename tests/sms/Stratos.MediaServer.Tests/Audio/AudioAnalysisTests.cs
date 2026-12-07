// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Stratos.Core.Audio;
using Stratos.Core.Items;
using Stratos.MediaServer.Audio;
using Stratos.MediaServer.Tests.Streaming;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Plugin.Music.Analysis;
using Stratos.Sdk;

namespace Stratos.MediaServer.Tests.Audio;

/// <summary>
/// Loudness and waveforms (MUS-04) with the real FFmpeg and generated test tones: EBU R128 says a stereo sine at −23 dBFS peak is
/// −23.0 LUFS (EBU Tech 3341, test case 1), within the ±0.5 LU of the acceptance. Skipped with a message when FFmpeg is not installed.
/// </summary>
public sealed class AudioAnalysisTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("stratos-audio-tests-").FullName;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>Verifies the summary parser on FFmpeg's real output format, and that nothing is returned when the integrated loudness is missing.</summary>
    [Fact]
    public void Parse_Summary_ReadsLoudnessRangeAndPeak()
    {
        // Arrange
        const string text = """
            [Parsed_ebur128_0 @ 0x55] Summary:

              Integrated loudness:
                I:         -23.0 LUFS
                Threshold: -33.0 LUFS

              Loudness range:
                LRA:         0.1 LU
                Threshold: -43.0 LUFS

              True peak:
                Peak:       -23.0 dBFS
            """;

        // Act
        var measurement = EbuR128Output.Parse(text, 20_000);

        // Assert
        measurement.Should().Be(new LoudnessMeasurement(-23.0, 0.1, -23.0, 20_000));
        EbuR128Output.Parse("nothing here", 1).Should().BeNull();
    }

    /// <summary>Verifies the album rule: the energy mean weighted by length, which for −23 and −17 LUFS tones of equal length is about −19.04.</summary>
    [Fact]
    public void From_TwoTracks_IsTheEnergyMeanWeightedByLength()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);
        TrackAnalysis[] tracks =
        [
            new(Guid.CreateVersion7(), "a", 60_000, -23.0, 0, -22, [1], now),
            new(Guid.CreateVersion7(), "b", 60_000, -17.0, 0, -16, [1], now),
        ];

        // Act
        var album = AlbumLoudness.From(Guid.CreateVersion7(), tracks, now);

        // Assert
        album.IntegratedLufs.Should().BeApproximately(-19.04, 0.01);
        album.TruePeakDbtp.Should().Be(-16);
        album.TrackCount.Should().Be(2);
    }

    /// <summary>Verifies that album aggregation rejects zero-duration tracks and non-finite loudness data.</summary>
    [Fact]
    public void From_InvalidTrackValues_Throws()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);
        var id = Guid.CreateVersion7();
        var zeroDuration = new TrackAnalysis(id, "a", 0, -14.0, 0, -1.0, [1], now);
        var nonFinite = new TrackAnalysis(id, "b", 60_000, double.NaN, 0, -1.0, [1], now);

        // Act
        var zeroDurationAlbum = () => AlbumLoudness.From(id, [zeroDuration], now);
        var nonFiniteAlbum = () => AlbumLoudness.From(id, [nonFinite], now);

        // Assert
        zeroDurationAlbum.Should().Throw<ArgumentOutOfRangeException>();
        nonFiniteAlbum.Should().Throw<ArgumentOutOfRangeException>();
    }

    /// <summary>
    /// Verifies the acceptance of MUS-04.1: stereo 1 kHz tones at −23, −14 and −30 dBFS peak measure −23.0, −14.0 and −30.0 LUFS
    /// within ±0.5, and an album job over two tones (−23 and −17) stores the album loudness within ±0.5 of −19.04.
    /// </summary>
    [Fact]
    public async Task Job_TestTones_GiveTheExpectedLufsAndAWaveform()
    {
        // Arrange
        Assert.SkipUnless(TestFfmpeg.IsInstalled, TestFfmpeg.Missing);
        await using var world = await StreamWorld.StartAsync(_folder);
        await using var scope = world.Services.CreateAsyncScope();
        var analyzer = scope.ServiceProvider.GetRequiredService<IAudioAnalyzer>();
        var quiet = await AddToneAsync(world, "quiet", -23, seconds: 20);
        var loud = await AddToneAsync(world, "loud", -14, seconds: 20);
        var faint = await AddToneAsync(world, "faint", -30, seconds: 20);

        // Act
        var quietResult = await analyzer.MeasureLoudnessAsync(quiet, Cancel);
        var loudResult = await analyzer.MeasureLoudnessAsync(loud, Cancel);
        var faintResult = await analyzer.MeasureLoudnessAsync(faint, Cancel);
        var waveform = await analyzer.ComputeWaveformAsync(loud, 100, Cancel);

        // Assert
        quietResult.IsSuccess.Should().BeTrue(quietResult.IsFailure ? quietResult.Error.Code : null);
        quietResult.Value.IntegratedLufs.Should().BeApproximately(-23.0, 0.5);
        loudResult.Value.IntegratedLufs.Should().BeApproximately(-14.0, 0.5);
        faintResult.Value.IntegratedLufs.Should().BeApproximately(-30.0, 0.5);
        quietResult.Value.DurationMs.Should().Be(20_000);
        waveform.IsSuccess.Should().BeTrue();
        waveform.Value.Should().HaveCount(100);

        // A sine of −14 dBFS peak is 0.1995 of full scale: every bucket near 51 of 255.
        waveform.Value.Skip(2).Should().OnlyContain(peak => peak >= 49 && peak <= 53);
    }

    /// <summary>Verifies the job end to end on two tones of one album: both tracks and the album are stored, and a second run leaves the stored time alone.</summary>
    [Fact]
    public async Task AnalyzeTrackJob_AlbumOfTwoTones_StoresTracksAndAlbum()
    {
        // Arrange
        Assert.SkipUnless(TestFfmpeg.IsInstalled, TestFfmpeg.Missing);
        await using var world = await StreamWorld.StartAsync(_folder);
        await using var scope = world.Services.CreateAsyncScope();
        var items = scope.ServiceProvider.GetRequiredService<IMediaItemRepository>();
        var album = MediaItem.Create(Guid.CreateVersion7(), world.LocalLibrary.Id, ItemKind.Album, "Tones", world.Clock.GetUtcNow()).Value;
        (await items.AddAsync(album, Cancel)).IsSuccess.Should().BeTrue();
        var one = await AddToneAsync(world, "one", -23, seconds: 10, parent: album.Id);
        var two = await AddToneAsync(world, "two", -17, seconds: 10, parent: album.Id);
        var store = scope.ServiceProvider.GetRequiredService<IAnalysisStore>();
        var handler = new AnalyzeTrackJobHandler(items, scope.ServiceProvider.GetRequiredService<IAudioAnalyzer>(), store, world.Clock, NullLogger<AnalyzeTrackJobHandler>.Instance);

        // Act
        var first = await handler.RunAsync(ContextOf(one), Cancel);
        var albumAfterOne = await store.GetAlbumAsync(album.Id, Cancel);
        var second = await handler.RunAsync(ContextOf(two), Cancel);
        var stored = await store.GetAlbumAsync(album.Id, Cancel);
        var track = await store.GetTrackAsync(one, Cancel);
        world.Clock.Advance(TimeSpan.FromHours(1));
        var again = await handler.RunAsync(ContextOf(one), Cancel);
        var trackAgain = await store.GetTrackAsync(one, Cancel);

        // Assert
        first.Succeeded.Should().BeTrue(first.Error);
        second.Succeeded.Should().BeTrue(second.Error);
        again.Succeeded.Should().BeTrue();
        albumAfterOne.Should().BeNull("the album is worked out when every track is measured");
        stored!.TrackCount.Should().Be(2);
        stored.IntegratedLufs.Should().BeApproximately(-19.04, 0.5);
        track!.IntegratedLufs.Should().BeApproximately(-23.0, 0.5);
        track.WaveformPeaks.Should().HaveCount(AnalyzeTrackJobHandler.WaveformPeakCount);
        trackAgain!.AnalyzedAt.Should().Be(track.AnalyzedAt, "current numbers are not measured again");
    }

    /// <summary>Verifies that a track queues a low-priority job and an album does not.</summary>
    [Fact]
    public async Task Enqueuer_TrackAndAlbumItems_QueuesAJobAndAlbumDoesNot()
    {
        // Arrange
        var queue = Substitute.For<IBackgroundJobQueue>();
        var enqueuer = new AnalyzeTrackEnqueuer(queue);
        var track = Guid.CreateVersion7();
        var now = new DateTimeOffset(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);

        // Act
        await enqueuer.HandleAsync(new Stratos.Core.Events.ItemAdded(track, Guid.CreateVersion7(), ItemKind.Track, now), Cancel);
        await enqueuer.HandleAsync(new Stratos.Core.Events.ItemUpdated(Guid.CreateVersion7(), Guid.CreateVersion7(), ItemKind.Album, now), Cancel);

        // Assert
        queue.ReceivedCalls().Should().HaveCount(1);
        await queue.Received(1).EnqueueAsync(new BackgroundJobRequest(AnalyzeTrackJobHandler.JobKind, track, Stratos.Sdk.Jobs.BackgroundJobPriority.Low), Cancel);
    }

    private static BackgroundJobContext ContextOf(Guid item) =>
        new(Guid.CreateVersion7(), AnalyzeTrackJobHandler.JobKind, item, null, 1, new Progress<double>());

    // A stereo 1 kHz sine with the same signal on both channels: its integrated loudness in LUFS equals its peak level in dBFS.
    private async Task<Guid> AddToneAsync(StreamWorld world, string name, double peakDbfs, int seconds, Guid? parent = null)
    {
        var relative = $"Tones/{name}.flac";
        var path = Path.Combine(_folder, "Tones", $"{name}.flac");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var amplitude = Math.Pow(10, peakDbfs / 20).ToString("0.000000", CultureInfo.InvariantCulture);
        var start = new ProcessStartInfo("ffmpeg") { UseShellExecute = false, RedirectStandardError = true };
        foreach (var argument in new[]
        {
            "-v", "error", "-y", "-f", "lavfi", "-i",
            $"aevalsrc=exprs={amplitude}*sin(2*PI*1000*t)|{amplitude}*sin(2*PI*1000*t):s=48000:d={seconds}", "-c:a", "flac", path,
        })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var errors = await process.StandardError.ReadToEndAsync(Cancel);
        await process.WaitForExitAsync(Cancel);
        process.ExitCode.Should().Be(0, errors);

        var item = MediaItem.Create(
            Guid.CreateVersion7(), world.LocalLibrary.Id, ItemKind.Track, name, world.Clock.GetUtcNow(), parentId: parent,
            rootId: world.LocalLibrary.Roots[0].Id, path: relative, durationMs: seconds * 1000L).Value;
        (await world.Services.GetRequiredService<IMediaItemRepository>().AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        return item.Id;
    }
}
