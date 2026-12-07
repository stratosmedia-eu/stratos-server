// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Storage;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Inputs;
using Stratos.MediaEngine.Running;
using Stratos.MediaServer.Configuration;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk;

namespace Stratos.MediaServer.Intro;

/// <summary>
/// Fingerprints the first and the last minutes of an episode's sound (INTRO-01): FFmpeg cuts each stretch to a mono 11 kHz WAV
/// in the temp folder, <c>fpcalc -raw</c> fingerprints it, and the result is stored per item as <see cref="IntroFingerprints"/>.
/// </summary>
/// <remarks>
/// <c>fpcalc</c> cannot start in the middle of a file, which is why FFmpeg cuts the last minutes out first (through the same
/// <see cref="IFfmpegRunner"/> rules as every FFmpeg run). Runs as a low-priority analysis job (TRK-01). Idempotent: current
/// fingerprints (same file, same settings) end the job at once. A film shorter than the first stretch gets one region only.
/// </remarks>
/// <param name="items">Reads the item.</param>
/// <param name="libraries">Reads the root the item's file is on.</param>
/// <param name="rootResolver">Turns a root into a storage root with its logon.</param>
/// <param name="inputs">Gives FFmpeg the file.</param>
/// <param name="runner">Runs FFmpeg.</param>
/// <param name="fpcalc">Runs <c>fpcalc</c>.</param>
/// <param name="server">The server options (cache folder).</param>
/// <param name="intro">The intro settings (minutes).</param>
/// <param name="logger">The log.</param>
internal sealed partial class FingerprintJobHandler(
    IMediaItemRepository items,
    ILibraryRepository libraries,
    IStorageRootResolver rootResolver,
    IMediaInputResolver inputs,
    IFfmpegRunner runner,
    IFpcalc fpcalc,
    IOptions<StratosOptions> server,
    IOptions<IntroOptions> intro,
    ILogger<FingerprintJobHandler> logger) : IBackgroundJobHandler
{
    /// <summary>The kind of the job.</summary>
    public const string JobKind = "intro.fingerprint";

    private const int SampleRate = 11_025;

    /// <summary>How much shorter than asked a cut may be before the end of the audio is looked up (GAPS #138).</summary>
    private const long ShortCutToleranceMs = 5_000;

    /// <summary>The least audio a credits stretch needs for <c>fpcalc</c>; with less, the episode has no credits fingerprint.</summary>
    private const long MinCreditsMs = 10_000;

    /// <inheritdoc/>
    public string Kind => JobKind;

    /// <inheritdoc/>
    public async Task<BackgroundJobResult> RunAsync(BackgroundJobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.ItemId is not { } itemId)
        {
            return BackgroundJobResult.Fail("An intro fingerprint job needs an item.");
        }

        if (!fpcalc.IsAvailable())
        {
            return BackgroundJobResult.Fail(IntroErrors.FpcalcMissing.Code);
        }

        if (await items.GetByIdAsync(itemId, cancellationToken).ConfigureAwait(false) is not { RootId: { } rootId, Path: { } path, DurationMs: > 0 } item
            || item.Kind != ItemKind.Episode)
        {
            return BackgroundJobResult.Success;
        }

        var settings = intro.Value;
        var regions = Plan(item.DurationMs.Value, Math.Max(1, settings.FirstMinutes), Math.Max(1, settings.LastMinutes));
        var key = Key(path, item.DateModified, settings);
        var directory = IntroFingerprints.DirectoryOf(server.Value.CacheDir, itemId);
        if (await IntroFingerprints.ReadAsync(directory, cancellationToken).ConfigureAwait(false) is { } current && current.Key == key)
        {
            return BackgroundJobResult.Success;
        }

        var libraryRoot = (await libraries.ListAsync(cancellationToken).ConfigureAwait(false)).SelectMany(library => library.Roots).FirstOrDefault(root => root.Id == rootId);
        if (libraryRoot is null)
        {
            return BackgroundJobResult.Fail("The item's root no longer exists.");
        }

        var resolved = await inputs.ResolveAsync(await rootResolver.ResolveAsync(libraryRoot, cancellationToken).ConfigureAwait(false), path, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (resolved.IsFailure)
        {
            return StorageErrors.IsOffline(resolved.Error) ? BackgroundJobResult.RetryLater(resolved.Error.Code) : BackgroundJobResult.Fail(resolved.Error.Code);
        }

        using var lease = resolved.Value;
        var done = new List<FingerprintRegion>();
        for (var i = 0; i < regions.Count; i++)
        {
            var (name, startMs, lengthMs) = regions[i];
            var tailTemp = string.Empty;
            var keepFailedAudio = settings.KeepFailedAudio;
            var wavDirectory = keepFailedAudio
                ? Path.Combine(server.Value.CacheDir, "intro", "failed-audio")
                : Path.GetTempPath();
            if (keepFailedAudio) Directory.CreateDirectory(wavDirectory);
            var wav = Path.Combine(wavDirectory, keepFailedAudio
                ? $"{itemId:N}-{name}-{Guid.NewGuid():N}.wav"
                : $"stratos-intro-{Guid.NewGuid():N}.wav");
            var retainWav = false;
            try
            {
                var cut = await runner.RunAsync(CutCommand(lease.Input, startMs, lengthMs, wav), cancellationToken: cancellationToken).ConfigureAwait(false);
                if (cut.IsFailure)
                {
                    LogFailed(logger, itemId, cut.Error.Code);
                    return StorageErrors.IsOffline(cut.Error) ? BackgroundJobResult.RetryLater(cut.Error.Code) : BackgroundJobResult.Fail(cut.Error.Code);
                }

                if (name == FingerprintRegion.Credits)
                {
                    var actualMs = await WavAudio.DurationMsAsync(wav, cancellationToken).ConfigureAwait(false);
                    if (actualMs < lengthMs - ShortCutToleranceMs)
                    {
                        // The container says the episode is longer than its audio (a subtitle track can state more): re-cut from the
                        // end of the first stretch to the real end and keep the last minutes of that (GAPS #138).
                        var fromMs = regions[0].LengthMs;
                        tailTemp = wav + ".tail.wav";
                        var rest = await runner.RunAsync(CutCommand(lease.Input, fromMs, null, tailTemp), cancellationToken: cancellationToken).ConfigureAwait(false);
                        if (rest.IsFailure)
                        {
                            LogFailed(logger, itemId, rest.Error.Code);
                            return StorageErrors.IsOffline(rest.Error) ? BackgroundJobResult.RetryLater(rest.Error.Code) : BackgroundJobResult.Fail(rest.Error.Code);
                        }

                        var restMs = await WavAudio.DurationMsAsync(tailTemp, cancellationToken).ConfigureAwait(false);
                        var keptMs = restMs >= MinCreditsMs
                            ? await WavAudio.WriteTailAsync(tailTemp, wav, lengthMs, cancellationToken).ConfigureAwait(false)
                            : 0;
                        if (keptMs < MinCreditsMs)
                        {
                            LogNoCredits(logger, itemId, restMs);
                            continue;
                        }

                        startMs = fromMs + restMs - keptMs;
                        lengthMs = keptMs;
                    }
                }

                var print = await fpcalc.FingerprintAsync(wav, (int)Math.Ceiling(lengthMs / 1000.0), cancellationToken).ConfigureAwait(false);
                if (print.IsFailure)
                {
                    LogFailed(logger, itemId, print.Error.Code);
                    retainWav = keepFailedAudio;
                    return BackgroundJobResult.Fail(IntroErrors.JobText(print.Error));
                }

                done.Add(new FingerprintRegion(name, startMs, lengthMs, FingerprintRegion.Pack(print.Value.Points)));
            }
            finally
            {
                if (!retainWav) File.Delete(wav);
                if (tailTemp.Length > 0) File.Delete(tailTemp);
            }

            context.Progress.Report((i + 1) / (double)regions.Count);
        }

        await new IntroFingerprints(key, done).WriteAsync(directory, cancellationToken).ConfigureAwait(false);
        if (item.ParentId is { } seasonId)
        {
            var seasonEpisodes = new List<(Guid Id, IntroFingerprints Fingerprints)>();
            foreach (var episode in await items.GetChildrenAsync(seasonId, cancellationToken).ConfigureAwait(false))
            {
                if (episode.Kind != ItemKind.Episode) continue;
                var fingerprints = await IntroFingerprints.ReadAsync(IntroFingerprints.DirectoryOf(server.Value.CacheDir, episode.Id), cancellationToken).ConfigureAwait(false);
                if (fingerprints is not null && fingerprints.Regions.Any(region => region.Name == FingerprintRegion.Intro))
                {
                    seasonEpisodes.Add((episode.Id, fingerprints));
                }
            }

            await IntroDetection.DetectAndStoreAsync(
                seasonId,
                seasonEpisodes,
                IntroDetectionCache.DirectoryOf(server.Value.CacheDir),
                cancellationToken).ConfigureAwait(false);
        }

        return BackgroundJobResult.Success;
    }

    /// <summary>Works out which stretches of an episode are fingerprinted.</summary>
    /// <param name="durationMs">The episode's length.</param>
    /// <param name="firstMinutes">The minutes taken from the start.</param>
    /// <param name="lastMinutes">The minutes taken from the end.</param>
    /// <returns>The intro stretch, and the credits stretch when the episode is longer than the intro stretch (they never overlap).</returns>
    internal static IReadOnlyList<(string Name, long StartMs, long LengthMs)> Plan(long durationMs, int firstMinutes, int lastMinutes)
    {
        var firstMs = Math.Min(durationMs, firstMinutes * 60_000L);
        var regions = new List<(string, long, long)> { (FingerprintRegion.Intro, 0, firstMs) };
        var creditsStart = Math.Max(firstMs, durationMs - (lastMinutes * 60_000L));
        if (durationMs - creditsStart >= 10_000)
        {
            regions.Add((FingerprintRegion.Credits, creditsStart, durationMs - creditsStart));
        }

        return regions;
    }

    private static FfmpegCommand CutCommand(MediaInput input, long startMs, long? lengthMs, string wav) =>
        new FfmpegCommandBuilder(FfmpegJobKind.Transcode)
            .Overwrite()
            .Input(input, source => source.SeekMs(startMs))
            .Output(MediaOutput.ToFile(wav), output =>
            {
                output
                    .Map(0, StreamKind.Audio, 0)
                    .AudioCodec(new FfmpegCodec("pcm_s16le"))
                    .AudioChannels(1)
                    .Option("-ar", SampleRate.ToString(CultureInfo.InvariantCulture))
                    .Format("wav");
                if (lengthMs is { } length)
                {
                    output.DurationMs(length);
                }
            })
            .Build();

    private static string Key(string path, DateTimeOffset modified, IntroOptions settings) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(
            CultureInfo.InvariantCulture, $"v1|{path}|{modified.UtcTicks}|{settings.FirstMinutes}|{settings.LastMinutes}"))))[..24];

    [LoggerMessage(Level = LogLevel.Information, Message = "Item {ItemId} has only {AudioMs} ms of audio after its first stretch, so it gets no credits fingerprint.")]
    private static partial void LogNoCredits(ILogger logger, Guid itemId, long audioMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Fingerprinting item {ItemId} failed ({Code}).")]
    private static partial void LogFailed(ILogger logger, Guid itemId, string code);
}
