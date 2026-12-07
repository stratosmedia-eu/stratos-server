// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text;

namespace Stratos.MediaEngine.Commands;

/// <summary>The options of one FFmpeg output, written before it. Handed to the callback of <see cref="FfmpegCommandBuilder.Output"/>.</summary>
public sealed class FfmpegOutputBuilder
{
    private readonly List<string> _arguments = [];

    internal FfmpegOutputBuilder()
    {
    }

    internal IReadOnlyList<string> Arguments => _arguments;

    internal bool HasFormat { get; private set; }

    /// <summary>Takes a stream of an input into this output (<c>-map 0:a:1</c>).</summary>
    /// <param name="inputIndex">The input, counted from 0 in the order of <see cref="FfmpegCommandBuilder.Input"/>.</param>
    /// <param name="kind">The stream type, or <c>null</c> for every type.</param>
    /// <param name="streamIndex">The stream among those of <paramref name="kind"/> (or among all), counted from 0; <c>null</c> for all of them.</param>
    /// <param name="optional">When <c>true</c>, a stream that does not exist is skipped instead of failing the run (<c>?</c>).</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when an index is negative.</exception>
    public FfmpegOutputBuilder Map(int inputIndex, StreamKind? kind = null, int? streamIndex = null, bool optional = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(inputIndex);
        var specifier = new StringBuilder(inputIndex.ToString(CultureInfo.InvariantCulture));
        if (kind is { } streamKind)
        {
            specifier.Append(':').Append(Letter(streamKind));
        }

        if (streamIndex is { } index)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index, nameof(streamIndex));
            specifier.Append(':').Append(index.ToString(CultureInfo.InvariantCulture));
        }

        if (optional)
        {
            specifier.Append('?');
        }

        return Add("-map", specifier.ToString());
    }

    /// <summary>Takes the output link of a <c>-filter_complex</c> chain into this output (<c>-map [out]</c>).</summary>
    /// <param name="label">The label without brackets.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="label"/> is not a valid label.</exception>
    public FfmpegOutputBuilder MapLabel(string label) => Add("-map", "[" + FfmpegName.RequireLabel(label, nameof(label)) + "]");

    /// <summary>Sets the video encoder (<c>-c:v</c>).</summary>
    /// <param name="codec">The encoder, or <see cref="FfmpegCodec.Copy"/>.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="codec"/> is <c>default</c>.</exception>
    public FfmpegOutputBuilder VideoCodec(FfmpegCodec codec) => Add("-c:v", FfmpegArguments.Codec(codec, nameof(codec)));

    /// <summary>Sets the audio encoder (<c>-c:a</c>).</summary>
    /// <param name="codec">The encoder, or <see cref="FfmpegCodec.Copy"/>.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="codec"/> is <c>default</c>.</exception>
    public FfmpegOutputBuilder AudioCodec(FfmpegCodec codec) => Add("-c:a", FfmpegArguments.Codec(codec, nameof(codec)));

    /// <summary>Sets the subtitle encoder (<c>-c:s</c>).</summary>
    /// <param name="codec">The encoder, or <see cref="FfmpegCodec.Copy"/>.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="codec"/> is <c>default</c>.</exception>
    public FfmpegOutputBuilder SubtitleCodec(FfmpegCodec codec) => Add("-c:s", FfmpegArguments.Codec(codec, nameof(codec)));

    /// <summary>Leaves video out (<c>-vn</c>).</summary>
    /// <returns>This builder.</returns>
    public FfmpegOutputBuilder NoVideo() => Add("-vn");

    /// <summary>Leaves audio out (<c>-an</c>).</summary>
    /// <returns>This builder.</returns>
    public FfmpegOutputBuilder NoAudio() => Add("-an");

    /// <summary>Leaves subtitles out (<c>-sn</c>).</summary>
    /// <returns>This builder.</returns>
    public FfmpegOutputBuilder NoSubtitles() => Add("-sn");

    /// <summary>Sets the video bit rate (<c>-b:v</c>).</summary>
    /// <param name="bitsPerSecond">The bit rate; more than 0.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="bitsPerSecond"/> is 0 or less.</exception>
    public FfmpegOutputBuilder VideoBitrate(long bitsPerSecond) => Add("-b:v", FfmpegArguments.Positive(bitsPerSecond, nameof(bitsPerSecond)));

    /// <summary>Sets the audio bit rate (<c>-ab</c>, the same option as <c>-b:a</c>; FFmpeg writes the same output for both, and <c>sme</c> serves only this spelling).</summary>
    /// <param name="bitsPerSecond">The bit rate; more than 0.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="bitsPerSecond"/> is 0 or less.</exception>
    public FfmpegOutputBuilder AudioBitrate(long bitsPerSecond) => Add("-ab", FfmpegArguments.Positive(bitsPerSecond, nameof(bitsPerSecond)));

    /// <summary>Sets the number of audio channels (<c>-ac</c>).</summary>
    /// <param name="channels">The channels; more than 0.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="channels"/> is 0 or less.</exception>
    public FfmpegOutputBuilder AudioChannels(int channels) => Add("-ac", FfmpegArguments.Positive(channels, nameof(channels)));

    /// <summary>Filters the video (<c>-vf</c>).</summary>
    /// <param name="graph">The filter graph; its values are escaped by FFmpeg's rules.</param>
    /// <returns>This builder.</returns>
    public FfmpegOutputBuilder VideoFilter(FilterGraph graph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        return Add("-vf", graph.ToString());
    }

    /// <summary>Filters the audio (<c>-af</c>).</summary>
    /// <param name="graph">The filter graph; its values are escaped by FFmpeg's rules.</param>
    /// <returns>This builder.</returns>
    public FfmpegOutputBuilder AudioFilter(FilterGraph graph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        return Add("-af", graph.ToString());
    }

    /// <summary>Writes a given format instead of guessing it from the file name (<c>-f</c>).</summary>
    /// <param name="format">The muxer name (<c>mp4</c>, <c>hls</c>, <c>image2</c>).</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="format"/> is not a valid FFmpeg name.</exception>
    public FfmpegOutputBuilder Format(string format)
    {
        HasFormat = true;
        return Add("-f", FfmpegName.Require(format, nameof(format)));
    }

    /// <summary>Stops writing after a length of time (<c>-t</c>).</summary>
    /// <param name="durationMs">The length in milliseconds; 0 or more.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="durationMs"/> is negative.</exception>
    public FfmpegOutputBuilder DurationMs(long durationMs) => Add("-t", FfmpegArguments.Seconds(durationMs, nameof(durationMs)));

    /// <summary>Stops after a number of video frames (<c>-frames:v</c>), such as 1 for a still image.</summary>
    /// <param name="frames">The frames; more than 0.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="frames"/> is 0 or less.</exception>
    public FfmpegOutputBuilder VideoFrames(int frames) => Add("-frames:v", FfmpegArguments.Positive(frames, nameof(frames)));

    /// <summary>Adds any other output option and its value, such as <c>-preset</c> or <c>-hls_time</c>.</summary>
    /// <param name="option">The option with its <c>-</c>, optionally with a stream specifier (<c>-crf</c>, <c>-profile:v</c>).</param>
    /// <param name="value">The value. It is one argument, so FFmpeg never reads it as an option.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="option"/> is not in that form or <paramref name="value"/> contains NUL.</exception>
    public FfmpegOutputBuilder Option(string option, string value) =>
        Add(FfmpegName.RequireOption(option, nameof(option)), FfmpegArguments.Value(value, nameof(value)));

    /// <summary>Adds any other output option that takes no value, such as <c>-shortest</c>.</summary>
    /// <param name="option">The option with its <c>-</c>.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="option"/> is not in the form <c>-name</c>.</exception>
    public FfmpegOutputBuilder Flag(string option) => Add(FfmpegName.RequireOption(option, nameof(option)));

    private static char Letter(StreamKind kind) => kind switch
    {
        StreamKind.Video => 'v',
        StreamKind.Audio => 'a',
        StreamKind.Subtitle => 's',
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown stream kind."),
    };

    private FfmpegOutputBuilder Add(params ReadOnlySpan<string> arguments)
    {
        foreach (var argument in arguments)
        {
            _arguments.Add(argument);
        }

        return this;
    }
}
