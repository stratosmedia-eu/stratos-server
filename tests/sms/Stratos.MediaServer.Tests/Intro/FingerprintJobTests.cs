// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;
using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Stratos.Core.Events;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.MediaEngine.Inputs;
using Stratos.MediaEngine.Running;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Intro;
using Stratos.MediaServer.Tests.Streaming;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk;
using Stratos.Sdk.Jobs;

namespace Stratos.MediaServer.Tests.Intro;

/// <summary>
/// The fingerprint job (INTRO-01) with the real FFmpeg and a fake <c>fpcalc</c> that checks what it is given, the health note
/// and the queueing when <c>fpcalc</c> is missing. The real <c>fpcalc</c> runs only when it is installed.
/// </summary>
public sealed class FingerprintJobTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("stratos-intro-tests-").FullName;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>
    /// Verifies that a 90 s episode (with the stretches set to 1 and 0.5 minutes) is cut to two mono 11 kHz WAV files, each handed
    /// to <c>fpcalc</c> with the right length, and the result is stored with both regions; a second run changes nothing.
    /// </summary>
    [Fact]
    public async Task RunAsync_Episode_FingerprintsTheStartAndTheEnd()
    {
        // Arrange
        Assert.SkipUnless(TestFfmpeg.IsInstalled, TestFfmpeg.Missing);
        await using var world = await StreamWorld.StartAsync(_folder);
        var episode = await AddEpisodeAsync(world, seconds: 90);
        var fake = new FakeFpcalc();
        var handler = HandlerOf(world, fake, firstMinutes: 1, lastMinutes: 1);

        // Act
        var first = await handler.RunAsync(ContextOf(episode), Cancel);
        var stored = await IntroFingerprints.ReadAsync(IntroFingerprints.DirectoryOf(CacheDir(world), episode), Cancel);
        var second = await handler.RunAsync(ContextOf(episode), Cancel);

        // Assert
        first.Succeeded.Should().BeTrue(first.Error);
        second.Succeeded.Should().BeTrue();
        fake.Calls.Should().HaveCount(2, "the second run found current fingerprints");
        fake.Calls.Select(call => call.Length).Should().Equal(60, 30);
        fake.Calls.Select(call => call.WavBytes).Should().OnlyContain(bytes => bytes > 0);
        stored.Should().NotBeNull();
        stored!.Regions.Select(region => (region.Name, region.StartMs, region.DurationMs)).Should().Equal(
            (FingerprintRegion.Intro, 0L, 60_000L),
            (FingerprintRegion.Credits, 60_000L, 30_000L));
        stored.Regions[0].Unpack().Should().Equal(1u, 2u, 3u);
        Directory.GetFiles(Path.GetTempPath(), "stratos-intro-*.wav").Should().BeEmpty("the cut files are deleted");
    }

    /// <summary>
    /// Verifies GAPS #138: when the item states a duration longer than the audio (a subtitle track can do that), the credits window
    /// lies past the end; the job finds the real end and fingerprints the last audio instead of failing.
    /// </summary>
    [Fact]
    public async Task RunAsync_DurationLongerThanAudio_FingerprintsTheRealEnd()
    {
        // Arrange
        Assert.SkipUnless(TestFfmpeg.IsInstalled, TestFfmpeg.Missing);
        await using var world = await StreamWorld.StartAsync(_folder);
        var episode = await AddEpisodeAsync(world, seconds: 90, statedSeconds: 200);
        var fake = new FakeFpcalc();
        var handler = HandlerOf(world, fake, firstMinutes: 1, lastMinutes: 1);

        // Act
        var result = await handler.RunAsync(ContextOf(episode), Cancel);
        var stored = await IntroFingerprints.ReadAsync(IntroFingerprints.DirectoryOf(CacheDir(world), episode), Cancel);

        // Assert
        result.Succeeded.Should().BeTrue(result.Error);
        stored.Should().NotBeNull();
        stored!.Regions.Select(region => region.Name).Should().Equal(FingerprintRegion.Intro, FingerprintRegion.Credits);
        var credits = stored.Regions[1];
        credits.StartMs.Should().BeInRange(59_000, 61_000);
        credits.DurationMs.Should().BeInRange(29_000, 31_000);
        fake.Calls.Select(call => call.WavBytes).Should().OnlyContain(bytes => bytes > 100_000);
        Directory.GetFiles(Path.GetTempPath(), "stratos-intro-*").Should().BeEmpty("the cut files are deleted");
    }

    /// <summary>Verifies that an episode with no audio left after the first stretch keeps its intro fingerprint and gets no credits one.</summary>
    [Fact]
    public async Task RunAsync_NoAudioAfterFirstStretch_StoresIntroOnly()
    {
        // Arrange
        Assert.SkipUnless(TestFfmpeg.IsInstalled, TestFfmpeg.Missing);
        await using var world = await StreamWorld.StartAsync(_folder);
        var episode = await AddEpisodeAsync(world, seconds: 65, statedSeconds: 200);
        var handler = HandlerOf(world, new FakeFpcalc(), firstMinutes: 1, lastMinutes: 1);

        // Act
        var result = await handler.RunAsync(ContextOf(episode), Cancel);
        var stored = await IntroFingerprints.ReadAsync(IntroFingerprints.DirectoryOf(CacheDir(world), episode), Cancel);

        // Assert
        result.Succeeded.Should().BeTrue(result.Error);
        stored!.Regions.Select(region => region.Name).Should().Equal(FingerprintRegion.Intro);
    }

    /// <summary>Verifies that the WAV helper reads a length and keeps the tail of a file with a header FFmpeg would write.</summary>
    [Fact]
    public async Task WavAudio_Tail_KeepsTheLastPartAndItsLength()
    {
        // Arrange
        var source = Path.Combine(_folder, "in.wav");
        var tail = Path.Combine(_folder, "tail.wav");
        var samples = new byte[11_025 * 2 * 4];
        for (var i = 0; i < samples.Length; i++) samples[i] = (byte)(i < samples.Length / 2 ? 1 : 2);
        await File.WriteAllBytesAsync(source, [.. MakeWav(samples)], Cancel);

        // Act
        var total = await WavAudio.DurationMsAsync(source, Cancel);
        var kept = await WavAudio.WriteTailAsync(source, tail, 1_000, Cancel);
        var tailBytes = await File.ReadAllBytesAsync(tail, Cancel);

        // Assert
        total.Should().Be(4_000);
        kept.Should().Be(1_000);
        (await WavAudio.DurationMsAsync(tail, Cancel)).Should().Be(1_000);
        tailBytes.Skip(44).Should().OnlyContain(value => value == 2);
        (await WavAudio.WriteTailAsync(source, tail, 60_000, Cancel)).Should().Be(4_000, "a tail longer than the file keeps the whole file");
    }

    private static byte[] MakeWav(byte[] data)
    {
        var header = new byte[44];
        "RIFF"u8.CopyTo(header);
        BitConverter.TryWriteBytes(header.AsSpan(4), 36 + data.Length);
        "WAVEfmt "u8.CopyTo(header.AsSpan(8));
        BitConverter.TryWriteBytes(header.AsSpan(16), 16);
        BitConverter.TryWriteBytes(header.AsSpan(20), (short)1);
        BitConverter.TryWriteBytes(header.AsSpan(22), (short)1);
        BitConverter.TryWriteBytes(header.AsSpan(24), 11_025);
        BitConverter.TryWriteBytes(header.AsSpan(28), 11_025 * 2);
        BitConverter.TryWriteBytes(header.AsSpan(32), (short)2);
        BitConverter.TryWriteBytes(header.AsSpan(34), (short)16);
        "data"u8.CopyTo(header.AsSpan(36));
        BitConverter.TryWriteBytes(header.AsSpan(40), data.Length);
        return [.. header, .. data];
    }

    /// <summary>Verifies that an opt-in keeps only the WAV whose fingerprint failed, in the cache.</summary>
    [Fact]
    public async Task RunAsync_FpcalcFailsAndKeepFailedAudioEnabled_KeepsDiagnosticWavInCache()
    {
        // Arrange
        Assert.SkipUnless(TestFfmpeg.IsInstalled, TestFfmpeg.Missing);
        await using var world = await StreamWorld.StartAsync(_folder);
        var episode = await AddEpisodeAsync(world, seconds: 90);
        var fake = new FakeFpcalc { Fail = true };
        var handler = HandlerOf(world, fake, firstMinutes: 1, lastMinutes: 1, keepFailedAudio: true);

        // Act
        var result = await handler.RunAsync(ContextOf(episode), Cancel);
        var failedAudioDirectory = Path.Combine(CacheDir(world), "intro", "failed-audio");

        // Assert
        result.Succeeded.Should().BeFalse();
        result.Error.Should().Be(IntroErrors.FpcalcFailed.Code);
        Directory.GetFiles(failedAudioDirectory, "*.wav").Should().ContainSingle();
        File.ReadAllBytes(Directory.GetFiles(failedAudioDirectory, "*.wav")[0]).Should().NotBeEmpty();
    }

    /// <summary>Verifies that failed fingerprint WAVs still use temporary storage and are deleted by default.</summary>
    [Fact]
    public async Task RunAsync_FpcalcFailsAndKeepFailedAudioDefault_DeletesWav()
    {
        // Arrange
        Assert.SkipUnless(TestFfmpeg.IsInstalled, TestFfmpeg.Missing);
        new IntroOptions().KeepFailedAudio.Should().BeFalse();
        await using var world = await StreamWorld.StartAsync(_folder);
        var episode = await AddEpisodeAsync(world, seconds: 90);
        var fake = new FakeFpcalc { Fail = true };
        var handler = HandlerOf(world, fake, firstMinutes: 1, lastMinutes: 1);

        // Act
        var result = await handler.RunAsync(ContextOf(episode), Cancel);

        // Assert
        result.Succeeded.Should().BeFalse();
        Directory.Exists(Path.Combine(CacheDir(world), "intro", "failed-audio")).Should().BeFalse();
        Directory.GetFiles(Path.GetTempPath(), "stratos-intro-*.wav").Should().BeEmpty();
    }

    /// <summary>Verifies that a missing <c>fpcalc</c> fails the job with the error code, queues nothing, and shows as a degraded health entry with a note.</summary>
    [Fact]
    public async Task FingerprintJob_MissingFpcalc_FailsJobQueuesNothingAndIsDegraded()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var missing = new FakeFpcalc { Available = false };
        var queue = Substitute.For<IBackgroundJobQueue>();
        var enqueuer = new FingerprintEnqueuer(queue, missing);
        var now = world.Clock.GetUtcNow();

        // Act
        await enqueuer.HandleAsync(new ItemAdded(Guid.CreateVersion7(), Guid.CreateVersion7(), ItemKind.Episode, now), Cancel);
        var job = await HandlerOf(world, missing).RunAsync(ContextOf(Guid.CreateVersion7()), Cancel);
        var health = await new FpcalcHealthCheck(missing).CheckHealthAsync(new HealthCheckContext(), Cancel);

        // Assert
        queue.ReceivedCalls().Should().BeEmpty();
        job.Succeeded.Should().BeFalse();
        job.Error.Should().Be(IntroErrors.FpcalcMissing.Code);
        health.Status.Should().Be(HealthStatus.Degraded);
        health.Description.Should().Contain("fpcalc");
    }

    /// <summary>Verifies that an added episode queues a low-priority job when <c>fpcalc</c> is there, and a film does not.</summary>
    [Fact]
    public async Task ItemAdded_EpisodeAndFilm_QueuesAJobAndFilmDoesNot()
    {
        // Arrange
        var queue = Substitute.For<IBackgroundJobQueue>();
        var enqueuer = new FingerprintEnqueuer(queue, new FakeFpcalc());
        var episode = Guid.CreateVersion7();
        var now = new DateTimeOffset(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);

        // Act
        await enqueuer.HandleAsync(new ItemAdded(episode, Guid.CreateVersion7(), ItemKind.Episode, now), Cancel);
        await enqueuer.HandleAsync(new ItemUpdated(Guid.CreateVersion7(), Guid.CreateVersion7(), ItemKind.Movie, now), Cancel);

        // Assert
        await queue.Received(1).EnqueueAsync(new BackgroundJobRequest(FingerprintJobHandler.JobKind, episode, BackgroundJobPriority.Low), Cancel);
        queue.ReceivedCalls().Should().HaveCount(1);
    }

    /// <summary>Verifies the real <c>fpcalc</c> on a generated tone: a fingerprint of the expected length. Skipped when <c>fpcalc</c> is not installed.</summary>
    [Fact]
    public async Task ProcessFpcalc_RealTool_FingerprintsAToneFile()
    {
        // Arrange
        var real = new ProcessFpcalc(Options.Create(new IntroOptions()), NullLogger<ProcessFpcalc>.Instance);
        Assert.SkipUnless(real.IsAvailable(), "fpcalc (Chromaprint) is not installed.");
        Assert.SkipUnless(TestFfmpeg.IsInstalled, TestFfmpeg.Missing);
        var wav = Path.Combine(_folder, "tone.wav");
        await TestFfmpeg.MakeFilmAsync(Path.Combine(_folder, "tone.mkv"), 12_000, Cancel);
        await File.WriteAllBytesAsync(wav, await ToWavAsync(Path.Combine(_folder, "tone.mkv")), Cancel);

        // Act
        var print = await real.FingerprintAsync(wav, 10, Cancel);

        // Assert
        print.IsSuccess.Should().BeTrue(print.IsFailure ? print.Error.Code : null);
        print.Value.Points.Count.Should().BeInRange(60, 100);
    }

    private static async Task<byte[]> ToWavAsync(string film)
    {
        var start = new System.Diagnostics.ProcessStartInfo("ffmpeg") { UseShellExecute = false, RedirectStandardOutput = true };
        foreach (var argument in new[] { "-v", "error", "-i", film, "-vn", "-ac", "1", "-ar", "11025", "-f", "wav", "-" })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = System.Diagnostics.Process.Start(start)!;
        using var memory = new MemoryStream();
        await process.StandardOutput.BaseStream.CopyToAsync(memory, Cancel);
        await process.WaitForExitAsync(Cancel);
        return memory.ToArray();
    }

    private static string CacheDir(StreamWorld world) => world.Services.GetRequiredService<IOptions<StratosOptions>>().Value.CacheDir;

    private static BackgroundJobContext ContextOf(Guid item) =>
        new(Guid.CreateVersion7(), FingerprintJobHandler.JobKind, item, null, 1, new Progress<double>());

    private static FingerprintJobHandler HandlerOf(StreamWorld world, FakeFpcalc fpcalc, int firstMinutes = 10, int lastMinutes = 5, bool keepFailedAudio = false)
    {
        var services = world.Services;
        return new FingerprintJobHandler(
            services.GetRequiredService<IMediaItemRepository>(),
            services.GetRequiredService<ILibraryRepository>(),
            services.GetRequiredService<IStorageRootResolver>(),
            services.GetRequiredService<IMediaInputResolver>(),
            services.GetRequiredService<IFfmpegRunner>(),
            fpcalc,
            services.GetRequiredService<IOptions<StratosOptions>>(),
            Options.Create(new IntroOptions { FirstMinutes = firstMinutes, LastMinutes = lastMinutes, KeepFailedAudio = keepFailedAudio }),
            NullLogger<FingerprintJobHandler>.Instance);
    }

    private async Task<Guid> AddEpisodeAsync(StreamWorld world, long seconds, long? statedSeconds = null)
    {
        var relative = "Show/Show S01E01.mkv";
        var path = Path.Combine(_folder, "Show", "Show S01E01.mkv");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await TestFfmpeg.MakeFilmAsync(path, seconds * 1000, Cancel);
        var item = MediaItem.Create(
            Guid.CreateVersion7(), world.LocalLibrary.Id, ItemKind.Episode, "Pilot", world.Clock.GetUtcNow(),
            rootId: world.LocalLibrary.Roots[0].Id, path: relative, durationMs: (statedSeconds ?? seconds) * 1000).Value;
        (await world.Services.GetRequiredService<IMediaItemRepository>().AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        return item.Id;
    }

    private sealed class FakeFpcalc : IFpcalc
    {
        public bool Available { get; init; } = true;

        public bool Fail { get; init; }

        public ConcurrentQueue<(int Length, long WavBytes)> CallQueue { get; } = new();

        public IReadOnlyList<(int Length, long WavBytes)> Calls => [.. CallQueue];

        public bool IsAvailable() => Available;

        public Task<Result<Fingerprint>> FingerprintAsync(string audioFile, int lengthSeconds, CancellationToken cancellationToken = default)
        {
            CallQueue.Enqueue((lengthSeconds, File.Exists(audioFile) ? new FileInfo(audioFile).Length : 0));
            return Task.FromResult<Result<Fingerprint>>(Fail ? IntroErrors.FpcalcFailed : new Fingerprint([1, 2, 3], lengthSeconds));
        }
    }
}
