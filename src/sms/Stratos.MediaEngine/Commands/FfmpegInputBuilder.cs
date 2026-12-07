// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Commands;

/// <summary>The options of one FFmpeg input, written before its <c>-i</c>. Handed to the callback of <see cref="FfmpegCommandBuilder.Input"/>.</summary>
public sealed class FfmpegInputBuilder
{
    private readonly List<string> _arguments = [];

    internal FfmpegInputBuilder()
    {
    }

    internal IReadOnlyList<string> Arguments => _arguments;

    /// <summary>Starts reading at a position (<c>-ss</c> before the input: a fast seek to the nearest key frame).</summary>
    /// <param name="positionMs">The position in milliseconds; 0 or more.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="positionMs"/> is negative.</exception>
    public FfmpegInputBuilder SeekMs(long positionMs)
    {
        _arguments.Add("-ss");
        _arguments.Add(FfmpegArguments.Seconds(positionMs, nameof(positionMs)));
        return this;
    }

    /// <summary>
    /// Makes the seek of <see cref="SeekMs"/> stop at the key frame for every stream (<c>-noaccurate_seek</c>), so
    /// re-encoded streams start where copied ones must.
    /// </summary>
    /// <returns>This builder.</returns>
    /// <remarks>
    /// Without it a copied video starts at the key frame before the position while a re-encoded audio starts at the
    /// position itself; players that line up the first samples of both then play the sound early.
    /// </remarks>
    public FfmpegInputBuilder NoAccurateSeek()
    {
        _arguments.Add("-noaccurate_seek");
        return this;
    }

    /// <summary>Reads the input as a given format instead of guessing it (<c>-f</c>).</summary>
    /// <param name="format">The demuxer name (<c>matroska</c>, <c>image2</c>).</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="format"/> is not a valid FFmpeg name.</exception>
    public FfmpegInputBuilder Format(string format)
    {
        _arguments.Add("-f");
        _arguments.Add(FfmpegName.Require(format, nameof(format)));
        return this;
    }

    /// <summary>Reads the input no faster than real time (<c>-re</c>), as a live stream would arrive.</summary>
    /// <returns>This builder.</returns>
    public FfmpegInputBuilder ReadAtNativeRate()
    {
        _arguments.Add("-re");
        return this;
    }

    /// <summary>Adds any other input option and its value, such as <c>-analyzeduration</c>.</summary>
    /// <param name="option">The option with its <c>-</c>, such as <c>-probesize</c>.</param>
    /// <param name="value">The value. It is one argument, so FFmpeg never reads it as an option.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="option"/> is not in the form <c>-name</c> or <paramref name="value"/> contains NUL.</exception>
    public FfmpegInputBuilder Option(string option, string value)
    {
        _arguments.Add(FfmpegName.RequireOption(option, nameof(option)));
        _arguments.Add(FfmpegArguments.Value(value, nameof(value)));
        return this;
    }
}
