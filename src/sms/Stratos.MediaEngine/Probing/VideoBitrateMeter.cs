// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Stratos.Core.Ffmpeg;
using Stratos.Core.Results;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Running;

namespace Stratos.MediaEngine.Probing;

/// <summary>
/// The <see cref="IVideoBitrateMeter"/> (ENG-04): one ffprobe run that lists the packets of the stream in a few windows, so a
/// file on a share is read in parts, not as a whole.
/// </summary>
/// <remarks>
/// <para>
/// <b>Windows.</b> Six windows of four seconds, in the middle of each sixth of the file. ffprobe starts each one at the
/// keyframe before it. A file of five minutes or less is read whole (shorter windows would leave gaps under the stretch rule); of a file of unknown length only the start is read.
/// </para>
/// <para>
/// <b>Rate.</b> The bytes of the packets over the time they cover. Packets are put in time order, a packet read twice
/// (windows that overlap) counts once, and a gap of more than five seconds starts a new stretch, so the time between the
/// windows is not counted.
/// </para>
/// </remarks>
/// <param name="runner">The only way the server starts ffprobe.</param>
public sealed class VideoBitrateMeter(IFfmpegRunner runner) : IVideoBitrateMeter
{
    private const int Windows = 6;
    private const int WindowSeconds = 4;
    private const long WholeFileUpToMs = 300_000;

    // A longer pause between two packets is the jump from one window to the next, not the video's own.
    private const double StretchGapSeconds = 5;

    // Less time than this says nothing about a file's rate.
    private const double LeastSeconds = 1;

    /// <inheritdoc/>
    public async Task<Result<long>> MeasureAsync(MediaInput input, int streamIndex, long? durationMs, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentOutOfRangeException.ThrowIfNegative(streamIndex);

        var builder = new FfprobeCommandBuilder(input)
            .ShowEntries("packet=pts_time,dts_time,duration_time,size")
            .Option("-select_streams", streamIndex.ToString(CultureInfo.InvariantCulture));
        if (Intervals(durationMs) is { } intervals)
        {
            builder.Option("-read_intervals", intervals);
        }

        // A background measurement: it gives way to playback.
        var run = await runner.RunAsync(builder.Build(), new FfmpegRunOptions { LowPriority = true }, cancellationToken).ConfigureAwait(false);
        if (run.IsFailure)
        {
            return run.Error;
        }

        if (run.Value.StandardOutputTruncated || Rate(run.Value.StandardOutput) is not { } rate)
        {
            return FfmpegErrors.Failed(0);
        }

        return rate;
    }

    // ffprobe's -read_intervals value, "start%+length" per window; null to read the whole file.
    private static string? Intervals(long? durationMs)
    {
        if (durationMs is not > 0)
        {
            return string.Create(CultureInfo.InvariantCulture, $"%+{Windows * WindowSeconds}");
        }

        return durationMs <= WholeFileUpToMs
            ? null
            : string.Join(',', Enumerable.Range(0, Windows).Select(window => string.Create(
                CultureInfo.InvariantCulture, $"{(window + 0.5) * durationMs.Value / 1000 / Windows:0.###}%+{WindowSeconds}")));
    }

    private static long? Rate(string json)
    {
        var packets = new SortedDictionary<double, (double Duration, long Size)>();
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("packets", out var list) || list.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            foreach (var packet in list.EnumerateArray())
            {
                if ((Number(packet, "pts_time") ?? Number(packet, "dts_time")) is { } time && Number(packet, "size") is > 0 and var size)
                {
                    packets[time] = (Math.Max(0, Number(packet, "duration_time") ?? 0), (long)size);
                }
            }
        }
        catch (JsonException)
        {
            return null;
        }

        long bytes = 0, stretchBytes = 0;
        double seconds = 0, start = 0, end = double.NegativeInfinity;
        foreach (var (time, packet) in packets)
        {
            if (time - end > StretchGapSeconds)
            {
                Close();
                (start, stretchBytes) = (time, 0);
            }

            end = time + packet.Duration;
            stretchBytes += packet.Size;
        }

        Close();
        return seconds >= LeastSeconds && Math.Round(bytes * 8 / seconds) is >= 1 and var rate ? (long)rate : null;

        // A stretch that covers no time (a single packet without a duration) is left out, bytes and all.
        void Close()
        {
            if (end > start)
            {
                bytes += stretchBytes;
                seconds += end - start;
            }
        }
    }

    // ffprobe writes times and sizes as text ("12.040000", "4096"), and leaves out what it does not know.
    private static double? Number(JsonElement packet, string name) =>
        packet.ValueKind == JsonValueKind.Object && packet.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            && double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
            ? number
            : null;
}
