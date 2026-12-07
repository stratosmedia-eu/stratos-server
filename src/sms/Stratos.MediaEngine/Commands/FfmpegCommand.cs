// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Commands;

/// <summary>
/// A finished FFmpeg or ffprobe command, made by <see cref="FfmpegCommandBuilder"/> or
/// <see cref="FfprobeCommandBuilder"/> and started by the runner.
/// </summary>
/// <remarks>
/// The arguments are a list and reach the process one by one through <c>ProcessStartInfo.ArgumentList</c>: no
/// command line is ever joined, and no shell is ever involved, so no character of a file name can split it or
/// start another command.
/// </remarks>
public sealed class FfmpegCommand
{
    internal FfmpegCommand(FfmpegTool tool, FfmpegJobKind kind, IReadOnlyList<string> arguments, IReadOnlyList<string> secrets, bool reportsProgress)
    {
        Tool = tool;
        Kind = kind;
        Arguments = arguments;
        Secrets = secrets;
        ReportsProgress = reportsProgress;
    }

    /// <summary>Gets the program to start.</summary>
    public FfmpegTool Tool { get; }

    /// <summary>Gets the pool of the concurrency limit the run waits in.</summary>
    public FfmpegJobKind Kind { get; }

    /// <summary>Gets the arguments, in order.</summary>
    public IReadOnlyList<string> Arguments { get; }

    /// <summary>Gets a value indicating whether FFmpeg writes progress to its standard output (<c>-progress pipe:1</c>).</summary>
    public bool ReportsProgress { get; }

    /// <summary>Gets the texts the runner removes from anything it logs (the job tokens of loopback inputs).</summary>
    internal IReadOnlyList<string> Secrets { get; }

    /// <summary>Returns the command for logs, with job tokens replaced by <c>***</c>.</summary>
    /// <returns>The tool and its arguments separated by spaces. Only for reading: never run it through a shell.</returns>
    public override string ToString() =>
        (Tool == FfmpegTool.Ffmpeg ? "ffmpeg " : "ffprobe ") + string.Join(' ', Arguments.Select(Redact));

    /// <summary>Replaces every secret of this command in a text.</summary>
    /// <param name="text">A text that may contain a secret (an argument, FFmpeg's error output).</param>
    /// <returns>The text with each secret replaced by <c>***</c>.</returns>
    internal string Redact(string text)
    {
        foreach (var secret in Secrets)
        {
            text = text.Replace(secret, "***", StringComparison.Ordinal);
        }

        return text;
    }
}
