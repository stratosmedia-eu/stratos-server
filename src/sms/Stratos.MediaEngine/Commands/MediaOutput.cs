// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Commands;

/// <summary>Where FFmpeg writes: a local file, or nowhere (the <c>null</c> muxer).</summary>
/// <remarks>
/// There is deliberately no standard-output form: the runner reads standard output as UTF-8 text (ffprobe's JSON,
/// progress), which would damage binary media. Images and segments go to files in the server's cache directory.
/// </remarks>
public sealed class MediaOutput
{
    private MediaOutput(string argument, string? format, string display)
    {
        Argument = argument;
        Format = format;
        Display = display;
    }

    /// <summary>Gets the <c>null</c> muxer, which decodes and encodes but writes nothing (for checks and measurements).</summary>
    public static MediaOutput Discard { get; } = new("-", "null", "null");

    /// <summary>Gets the argument at the end of the output's options.</summary>
    internal string Argument { get; }

    /// <summary>Gets the muxer this output needs when the caller sets none (the <c>null</c> muxer for <see cref="Discard"/>), or <c>null</c>.</summary>
    internal string? Format { get; }

    private string Display { get; }

    /// <summary>Creates an output to a file on this server, through FFmpeg's <c>file</c> protocol.</summary>
    /// <param name="path">The absolute path. FFmpeg creates or (with <see cref="FfmpegCommandBuilder.Overwrite"/>) replaces it.</param>
    /// <returns>The output.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is empty, not fully qualified, or contains a NUL character.</exception>
    public static MediaOutput ToFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (path.Contains('\0', StringComparison.Ordinal) || !Path.IsPathFullyQualified(path))
        {
            throw new ArgumentException("FFmpeg only writes to absolute file paths without NUL characters.", nameof(path));
        }

        return new MediaOutput("file:" + path, null, path);
    }

    /// <summary>Returns the output for logs.</summary>
    /// <returns>The path, or <c>null</c>.</returns>
    public override string ToString() => Display;
}
