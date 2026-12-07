// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaEngine.Ffmpeg;

namespace Stratos.MediaEngine.Tests.Ffmpeg;

/// <summary>Answers tool runs from recorded output instead of starting a process, and counts the runs.</summary>
internal sealed class FakeToolRunner : IToolRunner
{
    private readonly Dictionary<string, ToolOutput?> _answers = new(StringComparer.Ordinal);

    /// <summary>Gets how many times a tool was started.</summary>
    public int Runs { get; private set; }

    /// <summary>Reads a recorded fixture file.</summary>
    /// <param name="name">The file name below <c>Fixtures</c>.</param>
    /// <returns>The file's text.</returns>
    public static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    /// <summary>Gets the platform's file name of a tool.</summary>
    /// <param name="tool">The tool name without extension.</param>
    /// <returns>The file name.</returns>
    public static string Exe(string tool) => OperatingSystem.IsWindows() ? tool + ".exe" : tool;

    /// <summary>Makes the executable behave like a real FFmpeg and ffprobe pair.</summary>
    /// <param name="ffmpeg">The FFmpeg path.</param>
    /// <param name="ffprobe">The ffprobe path.</param>
    public void AddWorkingPair(string ffmpeg, string ffprobe)
    {
        Add(ffmpeg, "-version", 0, Fixture("ffmpeg-version.txt"));
        Add(ffprobe, "-version", 0, Fixture("ffprobe-version.txt"));
        Add(ffmpeg, "-hide_banner -encoders", 0, Fixture("encoders.txt"));
        Add(ffmpeg, "-hide_banner -decoders", 0, Fixture("decoders.txt"));
        Add(ffmpeg, "-hide_banner -hwaccels", 0, Fixture("hwaccels.txt"));
    }

    /// <summary>Sets the answer for one executable and argument list; <c>null</c> output means "could not start".</summary>
    /// <param name="executable">The executable.</param>
    /// <param name="arguments">The arguments joined with a space.</param>
    /// <param name="exitCode">The exit code.</param>
    /// <param name="output">The standard output.</param>
    public void Add(string executable, string arguments, int exitCode, string? output) =>
        _answers[executable + "|" + arguments] = output is null ? null : new ToolOutput(exitCode, output);

    /// <inheritdoc/>
    public Task<ToolOutput?> RunAsync(string executable, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        Runs++;
        _answers.TryGetValue(executable + "|" + string.Join(' ', arguments), out var answer);
        return Task.FromResult(answer);
    }
}
