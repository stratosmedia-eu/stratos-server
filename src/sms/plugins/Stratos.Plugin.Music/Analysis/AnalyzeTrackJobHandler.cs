// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Stratos.Core.Audio;
using Stratos.Core.Items;
using Stratos.Core.Storage;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk;

namespace Stratos.Plugin.Music.Analysis;

/// <summary>
/// Measures one track (MUS-04): its EBU R128 loudness and its waveform peaks, through <see cref="IAudioAnalyzer"/>, and once
/// every track of its album is measured, the album's loudness.
/// </summary>
/// <remarks>
/// A low-priority analysis job (TRK-01), so it pauses during transcodes and quiet hours. Idempotent: when the stored
/// analysis was made from the same file (path and modification time) the job ends at once.
/// </remarks>
/// <param name="items">Reads the track and the tracks of its album.</param>
/// <param name="analyzer">Measures the audio.</param>
/// <param name="store">Stores the numbers.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The log.</param>
internal sealed partial class AnalyzeTrackJobHandler(
    IMediaItemRepository items,
    IAudioAnalyzer analyzer,
    IAnalysisStore store,
    TimeProvider time,
    ILogger<AnalyzeTrackJobHandler> logger) : IBackgroundJobHandler
{
    /// <summary>The kind of the job.</summary>
    public const string JobKind = "music.analyze";

    /// <summary>The number of buckets of a track's waveform.</summary>
    public const int WaveformPeakCount = 1000;

    /// <inheritdoc/>
    public string Kind => JobKind;

    /// <inheritdoc/>
    public async Task<BackgroundJobResult> RunAsync(BackgroundJobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.ItemId is not { } trackId)
        {
            return BackgroundJobResult.Fail("A music analysis job needs a track.");
        }

        if (await items.GetByIdAsync(trackId, cancellationToken).ConfigureAwait(false) is not { Path: { } path } track || track.Kind != ItemKind.Track)
        {
            return BackgroundJobResult.Success;
        }

        var key = Key(path, track.DateModified);
        if (await store.GetTrackAsync(trackId, cancellationToken).ConfigureAwait(false) is not { } current || current.AnalysisKey != key)
        {
            var loudness = await analyzer.MeasureLoudnessAsync(trackId, cancellationToken).ConfigureAwait(false);
            if (loudness.IsFailure)
            {
                return Failed(trackId, loudness.Error);
            }

            context.Progress.Report(0.5);
            var peaks = await analyzer.ComputeWaveformAsync(trackId, WaveformPeakCount, cancellationToken).ConfigureAwait(false);
            if (peaks.IsFailure)
            {
                return Failed(trackId, peaks.Error);
            }

            var measured = loudness.Value;
            var duration = measured.DurationMs > 0 ? measured.DurationMs : track.DurationMs ?? 0;
            if (duration <= 0)
            {
                return BackgroundJobResult.Fail("The track has no length.");
            }

            await store.SaveTrackAsync(
                new TrackAnalysis(trackId, key, duration, measured.IntegratedLufs, measured.LoudnessRangeLu, measured.TruePeakDbtp, peaks.Value, time.GetUtcNow()),
                cancellationToken).ConfigureAwait(false);
        }

        if (track.ParentId is { } albumId)
        {
            await UpdateAlbumAsync(albumId, cancellationToken).ConfigureAwait(false);
        }

        context.Progress.Report(1);
        return BackgroundJobResult.Success;
    }

    private async Task UpdateAlbumAsync(Guid albumId, CancellationToken cancellationToken)
    {
        var trackIds = (await items.GetChildrenAsync(albumId, cancellationToken).ConfigureAwait(false))
            .Where(child => child.Kind == ItemKind.Track)
            .Select(child => child.Id)
            .ToArray();
        if (trackIds.Length == 0)
        {
            return;
        }

        var analyses = await store.GetTracksAsync(trackIds, cancellationToken).ConfigureAwait(false);
        if (analyses.Count == trackIds.Length)
        {
            await store.SaveAlbumAsync(AlbumLoudness.From(albumId, analyses, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        }
    }

    private BackgroundJobResult Failed(Guid trackId, Core.Results.Error error)
    {
        LogFailed(logger, trackId, error.Code);
        return StorageErrors.IsOffline(error) ? BackgroundJobResult.RetryLater(error.Code) : BackgroundJobResult.Fail(error.Code);
    }

    private static string Key(string path, DateTimeOffset modified) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"v1|{path}|{modified.UtcTicks}"))))[..24];

    [LoggerMessage(Level = LogLevel.Warning, Message = "Analysing track {TrackId} failed ({Code}).")]
    private static partial void LogFailed(ILogger logger, Guid trackId, string code);
}
