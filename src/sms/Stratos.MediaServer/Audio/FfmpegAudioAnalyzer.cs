// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Stratos.Core.Audio;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Inputs;
using Stratos.MediaEngine.Running;

namespace Stratos.MediaServer.Audio;

/// <summary>
/// The <see cref="IAudioAnalyzer"/> that runs FFmpeg through <see cref="IFfmpegRunner"/> (same rules as every FFmpeg run):
/// the <c>ebur128</c> filter for loudness, and mono 8 kHz raw PCM read back in C# for the waveform peaks.
/// </summary>
/// <param name="items">Reads the item.</param>
/// <param name="libraries">Reads the root the item's file is on.</param>
/// <param name="rootResolver">Turns a root into a storage root with its logon.</param>
/// <param name="inputs">Gives FFmpeg the file.</param>
/// <param name="runner">Runs FFmpeg.</param>
internal sealed class FfmpegAudioAnalyzer(
    IMediaItemRepository items,
    ILibraryRepository libraries,
    IStorageRootResolver rootResolver,
    IMediaInputResolver inputs,
    IFfmpegRunner runner) : IAudioAnalyzer
{
    private const int PeakSampleRate = 8_000;

    /// <inheritdoc/>
    public async Task<Result<LoudnessMeasurement>> MeasureLoudnessAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        var resolved = await ResolveAsync(itemId, cancellationToken).ConfigureAwait(false);
        if (resolved.IsFailure)
        {
            return resolved.Error;
        }

        var (lease, durationMs) = resolved.Value;
        using (lease)
        {
            var graph = FilterGraph.Of(new Filter("ebur128").With("peak", "true").With("framelog", "quiet"));
            var command = new FfmpegCommandBuilder(FfmpegJobKind.Transcode)
                .LogLevel(FfmpegLogLevel.Info)
                .Overwrite()
                .Input(lease.Input)
                .Output(MediaOutput.Discard, output => output.Map(0, StreamKind.Audio, 0).AudioFilter(graph))
                .Build();
            var run = await runner.RunAsync(command, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (run.IsFailure)
            {
                return run.Error;
            }

            return EbuR128Output.Parse(run.Value.StandardErrorTail, durationMs) is { } measurement ? measurement : AudioErrors.AnalysisFailed;
        }
    }

    /// <inheritdoc/>
    public async Task<Result<byte[]>> ComputeWaveformAsync(Guid itemId, int peakCount, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(peakCount);

        var resolved = await ResolveAsync(itemId, cancellationToken).ConfigureAwait(false);
        if (resolved.IsFailure)
        {
            return resolved.Error;
        }

        var (lease, _) = resolved.Value;
        var pcm = Path.Combine(Path.GetTempPath(), $"stratos-wave-{Guid.NewGuid():N}.pcm");
        using (lease)
        {
            try
            {
                var command = new FfmpegCommandBuilder(FfmpegJobKind.Transcode)
                    .Overwrite()
                    .Input(lease.Input)
                    .Output(MediaOutput.ToFile(pcm), output => output
                        .Map(0, StreamKind.Audio, 0)
                        .AudioCodec(new FfmpegCodec("pcm_s16le"))
                        .AudioChannels(1)
                        .Option("-ar", PeakSampleRate.ToString(CultureInfo.InvariantCulture))
                        .Format("s16le"))
                    .Build();
                var run = await runner.RunAsync(command, cancellationToken: cancellationToken).ConfigureAwait(false);
                if (run.IsFailure)
                {
                    return run.Error;
                }

                return await PeaksAsync(pcm, peakCount, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                File.Delete(pcm);
            }
        }
    }

    /// <summary>Reduces raw signed 16-bit little-endian mono samples to one byte per bucket.</summary>
    /// <param name="path">The raw file.</param>
    /// <param name="peakCount">The number of buckets.</param>
    /// <param name="cancellationToken">Token to cancel the read.</param>
    /// <returns>The loudest absolute sample of each bucket, scaled to 0 to 255; or <see cref="AudioErrors.AnalysisFailed"/> for an empty file.</returns>
    internal static async Task<Result<byte[]>> PeaksAsync(string path, int peakCount, CancellationToken cancellationToken)
    {
        var samples = new FileInfo(path).Length / 2;
        if (samples == 0)
        {
            return AudioErrors.AnalysisFailed;
        }

        var maxima = new int[peakCount];
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
        var buffer = new byte[1 << 16];
        long index = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length - (buffer.Length % 2)), cancellationToken).ConfigureAwait(false)) > 1)
        {
            for (var offset = 0; offset + 1 < read; offset += 2, index++)
            {
                var sample = (short)(buffer[offset] | (buffer[offset + 1] << 8));
                var bucket = (int)Math.Min(peakCount - 1, index * peakCount / samples);
                maxima[bucket] = Math.Max(maxima[bucket], Math.Abs((int)sample));
            }
        }

        var peaks = new byte[peakCount];
        for (var i = 0; i < peakCount; i++)
        {
            peaks[i] = (byte)Math.Min(255, (int)Math.Round(maxima[i] * 255.0 / 32768.0, MidpointRounding.AwayFromZero));
        }

        return peaks;
    }

    private async Task<Result<(MediaInputLease Lease, long DurationMs)>> ResolveAsync(Guid itemId, CancellationToken cancellationToken)
    {
        if (await items.GetByIdAsync(itemId, cancellationToken).ConfigureAwait(false) is not { RootId: { } rootId, Path: { } path } item)
        {
            return AudioErrors.ItemNotFound(itemId);
        }

        var libraryRoot = (await libraries.ListAsync(cancellationToken).ConfigureAwait(false)).SelectMany(library => library.Roots).FirstOrDefault(root => root.Id == rootId);
        if (libraryRoot is null)
        {
            return AudioErrors.ItemNotFound(itemId);
        }

        var lease = await inputs.ResolveAsync(await rootResolver.ResolveAsync(libraryRoot, cancellationToken).ConfigureAwait(false), path, cancellationToken: cancellationToken).ConfigureAwait(false);
        return lease.IsFailure ? lease.Error : (lease.Value, item.DurationMs ?? 0);
    }
}
