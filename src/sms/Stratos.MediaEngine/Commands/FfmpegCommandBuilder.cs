// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Commands;

/// <summary>Builds an FFmpeg command from typed parts: inputs, outputs, codecs, filter graphs.</summary>
/// <remarks>
/// <para>
/// There is no way to add a raw command line. Every value becomes exactly one argument, and every place a file name
/// goes gets FFmpeg's <c>file:</c> protocol prefix in front of an absolute path, so a name such as
/// <c>-y "; rm -rf ~.mkv</c> is neither an option nor a command: FFmpeg opens a file of that name.
/// </para>
/// <para>
/// Each input names the protocols it may use (<c>-protocol_whitelist file</c>, or <c>http,tcp</c> for a loopback
/// URL). FFmpeg already keeps what a local file refers to (a playlist's segments) to <c>file,crypto,data</c>; the
/// explicit list narrows that further and states it for the loopback input too.
/// The command always has <c>-nostdin</c>, <c>-hide_banner</c>, and <c>-n</c> (never overwrite) unless
/// <see cref="Overwrite"/> says otherwise.
/// </para>
/// </remarks>
public sealed class FfmpegCommandBuilder
{
    private readonly FfmpegJobKind _kind;
    private readonly List<string> _inputs = [];
    private readonly List<string> _outputs = [];
    private readonly List<string> _secrets = [];
    private readonly List<string> _global = [];
    private FfmpegLogLevel _logLevel = FfmpegLogLevel.Error;
    private bool _overwrite;
    private bool _progress;

    /// <summary>Starts a command.</summary>
    /// <param name="kind">The pool it waits in: <see cref="FfmpegJobKind.Transcode"/> by default, <see cref="FfmpegJobKind.Probe"/> for short reads such as one image.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="kind"/> is not a defined value.</exception>
    public FfmpegCommandBuilder(FfmpegJobKind kind = FfmpegJobKind.Transcode)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown job kind.");
        }

        _kind = kind;
    }

    /// <summary>Sets how much FFmpeg writes to its error output (<c>-v</c>); <see cref="FfmpegLogLevel.Error"/> by default.</summary>
    /// <param name="level">The level.</param>
    /// <returns>This builder.</returns>
    public FfmpegCommandBuilder LogLevel(FfmpegLogLevel level)
    {
        _logLevel = level;
        return this;
    }

    /// <summary>Lets FFmpeg replace output files that exist (<c>-y</c> instead of <c>-n</c>).</summary>
    /// <returns>This builder.</returns>
    public FfmpegCommandBuilder Overwrite()
    {
        _overwrite = true;
        return this;
    }

    /// <summary>
    /// Makes FFmpeg report its progress on its standard output (<c>-progress pipe:1 -nostats</c>), which the runner
    /// parses and hands to the caller's progress callback (the seam for HLS transcodes, STR-03).
    /// </summary>
    /// <returns>This builder.</returns>
    public FfmpegCommandBuilder WithProgress()
    {
        _progress = true;
        return this;
    }

    /// <summary>Adds an input.</summary>
    /// <param name="input">The file or loopback URL.</param>
    /// <param name="configure">Sets the input's options, or <c>null</c>.</param>
    /// <returns>This builder.</returns>
    public FfmpegCommandBuilder Input(MediaInput input, Action<FfmpegInputBuilder>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        var options = new FfmpegInputBuilder();
        configure?.Invoke(options);
        _inputs.AddRange(options.Arguments);
        _inputs.AddRange(["-protocol_whitelist", input.AllowedProtocols, "-i", input.Argument]);
        if (input.Secret is { } secret)
        {
            _secrets.Add(secret);
        }

        return this;
    }

    /// <summary>Adds an input that FFmpeg generates itself from a source filter graph (<c>-f lavfi</c>), such as silence or a test pattern.</summary>
    /// <param name="source">The graph, such as <c>color=size=16x16:duration=1</c>.</param>
    /// <returns>This builder.</returns>
    public FfmpegCommandBuilder GeneratedInput(FilterGraph source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _inputs.AddRange(["-f", "lavfi", "-i", source.ToString()]);
        return this;
    }

    /// <summary>Filters several inputs together (<c>-filter_complex</c>); outputs take its labelled links with <see cref="FfmpegOutputBuilder.MapLabel"/>.</summary>
    /// <param name="graph">The graph.</param>
    /// <returns>This builder.</returns>
    public FfmpegCommandBuilder FilterComplex(FilterGraph graph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        _global.AddRange(["-filter_complex", graph.ToString()]);
        return this;
    }

    /// <summary>Adds an output.</summary>
    /// <param name="output">The file, or <see cref="MediaOutput.Discard"/>.</param>
    /// <param name="configure">Sets the output's options, or <c>null</c>.</param>
    /// <returns>This builder.</returns>
    public FfmpegCommandBuilder Output(MediaOutput output, Action<FfmpegOutputBuilder>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        var options = new FfmpegOutputBuilder();
        configure?.Invoke(options);
        _outputs.AddRange(options.Arguments);
        if (output.Format is { } format && !options.HasFormat)
        {
            _outputs.AddRange(["-f", format]);
        }

        _outputs.Add(output.Argument);
        return this;
    }

    /// <summary>Finishes the command.</summary>
    /// <returns>The command, ready for the runner.</returns>
    /// <exception cref="InvalidOperationException">Thrown when there is no input or no output.</exception>
    public FfmpegCommand Build()
    {
        if (_inputs.Count == 0 || _outputs.Count == 0)
        {
            throw new InvalidOperationException("An FFmpeg command needs at least one input and one output.");
        }

        List<string> arguments = ["-hide_banner", "-nostdin", "-v", Level(_logLevel), _overwrite ? "-y" : "-n"];
        if (_progress)
        {
            arguments.AddRange(["-progress", "pipe:1", "-nostats"]);
        }

        arguments.AddRange(_inputs);
        arguments.AddRange(_global);
        arguments.AddRange(_outputs);
        return new FfmpegCommand(FfmpegTool.Ffmpeg, _kind, arguments.ToArray(), _secrets.ToArray(), _progress);
    }

    internal static string Level(FfmpegLogLevel level) => level switch
    {
        FfmpegLogLevel.Error => "error",
        FfmpegLogLevel.Warning => "warning",
        FfmpegLogLevel.Info => "info",
        _ => throw new ArgumentOutOfRangeException(nameof(level), level, "Unknown log level."),
    };
}
