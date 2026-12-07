// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;

namespace Stratos.MediaEngine.Running;

/// <summary>Turns the <c>key=value</c> lines of <c>-progress pipe:1</c> into <see cref="FfmpegProgress"/> reports.</summary>
/// <remarks>
/// FFmpeg writes a block of lines (<c>frame=</c>, <c>out_time_us=</c>, <c>speed=1.5x</c>, …) that ends with
/// <c>progress=continue</c> or <c>progress=end</c>; each block becomes one report. Unknown keys are ignored and a
/// value FFmpeg does not know yet (<c>N/A</c>) is <c>null</c>, so a newer FFmpeg with more keys still works.
/// </remarks>
/// <param name="report">Receives each finished block.</param>
internal sealed class FfmpegProgressParser(Action<FfmpegProgress> report)
{
    private long? _outTimeMs;
    private long? _frame;
    private double? _speed;
    private long? _totalSize;

    /// <summary>Reads one line of FFmpeg's progress output.</summary>
    /// <param name="line">The line, without its line break.</param>
    public void Feed(string line)
    {
        var separator = line.IndexOf('=', StringComparison.Ordinal);
        if (separator <= 0)
        {
            return;
        }

        var key = line.AsSpan(0, separator).Trim();
        var value = line.AsSpan(separator + 1).Trim();
        switch (key)
        {
            case "out_time_us":
                _outTimeMs = ParseLong(value) is { } microseconds and >= 0 ? microseconds / 1000 : null;
                break;
            case "frame":
                _frame = ParseLong(value);
                break;
            case "total_size":
                _totalSize = ParseLong(value);
                break;
            case "speed":
                _speed = double.TryParse(value.TrimEnd('x'), NumberStyles.Float, CultureInfo.InvariantCulture, out var speed) ? speed : null;
                break;
            case "progress":
                report(new FfmpegProgress(_outTimeMs, _frame, _speed, _totalSize, value.SequenceEqual("end")));
                break;
            default:
                break;
        }
    }

    private static long? ParseLong(ReadOnlySpan<char> value) =>
        long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : null;
}
