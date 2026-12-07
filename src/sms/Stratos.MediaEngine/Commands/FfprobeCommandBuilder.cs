// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Commands;

/// <summary>Builds an ffprobe command that prints JSON for one input.</summary>
/// <remarks>
/// The same rules as <see cref="FfmpegCommandBuilder"/>: one argument per value, <c>file:</c> before an absolute
/// path, and a protocol whitelist for the input. The JSON goes to the standard output, which the runner returns.
/// </remarks>
public sealed class FfprobeCommandBuilder
{
    private readonly MediaInput _input;
    private readonly List<string> _sections = [];
    private readonly List<string> _options = [];
    private FfmpegLogLevel _logLevel = FfmpegLogLevel.Error;

    /// <summary>Starts a command for one input.</summary>
    /// <param name="input">The file or loopback URL to read.</param>
    public FfprobeCommandBuilder(MediaInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        _input = input;
    }

    /// <summary>Prints the container: format, duration, bit rate, tags (<c>-show_format</c>).</summary>
    /// <returns>This builder.</returns>
    public FfprobeCommandBuilder ShowFormat() => Section("-show_format");

    /// <summary>Prints every stream (<c>-show_streams</c>).</summary>
    /// <returns>This builder.</returns>
    public FfprobeCommandBuilder ShowStreams() => Section("-show_streams");

    /// <summary>Prints the chapters (<c>-show_chapters</c>).</summary>
    /// <returns>This builder.</returns>
    public FfprobeCommandBuilder ShowChapters() => Section("-show_chapters");

    /// <summary>Prints only the named entries (<c>-show_entries</c>), such as <c>packet=size</c>.</summary>
    /// <param name="entries">The sections and their fields.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="entries"/> contains NUL.</exception>
    public FfprobeCommandBuilder ShowEntries(string entries)
    {
        _sections.Add("-show_entries");
        _sections.Add(FfmpegArguments.Value(entries, nameof(entries)));
        return this;
    }

    /// <summary>Sets how much ffprobe writes to its error output (<c>-v</c>); <see cref="FfmpegLogLevel.Error"/> by default.</summary>
    /// <param name="level">The level.</param>
    /// <returns>This builder.</returns>
    public FfprobeCommandBuilder LogLevel(FfmpegLogLevel level)
    {
        _logLevel = level;
        return this;
    }

    /// <summary>Adds any other option and its value before the input, such as <c>-analyzeduration</c> or <c>-select_streams</c>.</summary>
    /// <param name="option">The option with its <c>-</c>.</param>
    /// <param name="value">The value. It is one argument, so ffprobe never reads it as an option.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="option"/> is not in the form <c>-name</c> or <paramref name="value"/> contains NUL.</exception>
    public FfprobeCommandBuilder Option(string option, string value)
    {
        _options.Add(FfmpegName.RequireOption(option, nameof(option)));
        _options.Add(FfmpegArguments.Value(value, nameof(value)));
        return this;
    }

    /// <summary>Finishes the command.</summary>
    /// <returns>The command, in the <see cref="FfmpegJobKind.Probe"/> pool.</returns>
    /// <exception cref="InvalidOperationException">Thrown when no section was asked for.</exception>
    public FfmpegCommand Build()
    {
        if (_sections.Count == 0)
        {
            throw new InvalidOperationException("An ffprobe command needs at least one section (format, streams, chapters, entries).");
        }

        List<string> arguments = ["-hide_banner", "-v", FfmpegCommandBuilder.Level(_logLevel), "-print_format", "json"];
        arguments.AddRange(_sections);
        arguments.AddRange(_options);
        arguments.AddRange(["-protocol_whitelist", _input.AllowedProtocols, "-i", _input.Argument]);
        string[] secrets = _input.Secret is { } secret ? [secret] : [];
        return new FfmpegCommand(FfmpegTool.Ffprobe, FfmpegJobKind.Probe, arguments.ToArray(), secrets, reportsProgress: false);
    }

    private FfprobeCommandBuilder Section(string option)
    {
        if (!_sections.Contains(option, StringComparer.Ordinal))
        {
            _sections.Add(option);
        }

        return this;
    }
}
