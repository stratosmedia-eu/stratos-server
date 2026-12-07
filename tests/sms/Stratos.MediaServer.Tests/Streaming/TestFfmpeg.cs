// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics;

namespace Stratos.MediaServer.Tests.Streaming;

/// <summary>The FFmpeg on the PATH, for making the test files of the HLS tests (STR-03a, JFC-04b).</summary>
internal static class TestFfmpeg
{
    /// <summary>The message of a test that needs FFmpeg where it is missing.</summary>
    public const string Missing = "Needs FFmpeg on the PATH (with libx264 and the AAC encoder); it is not installed.";

    private static readonly Lazy<bool> _installed = new(() =>
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("ffmpeg", "-hide_banner -version") { RedirectStandardOutput = true, UseShellExecute = false });
            process!.WaitForExit(10_000);
            return process.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    });

    /// <summary>Gets a value indicating whether FFmpeg runs.</summary>
    public static bool IsInstalled => _installed.Value;

    /// <summary>Makes a Matroska film: H.264 320×240 at 25 fps (a keyframe every 2 s) and stereo AC-3.</summary>
    /// <param name="path">The file to write.</param>
    /// <param name="durationMs">Its length.</param>
    /// <param name="cancellationToken">Token to cancel the run.</param>
    /// <param name="framesPerSecond">The video frame rate; lower rates make long test fixtures cheaper to encode.</param>
    /// <returns>A task that completes when the file is written.</returns>
    public static async Task MakeFilmAsync(string path, long durationMs, CancellationToken cancellationToken, int framesPerSecond = 25)
    {
        var seconds = (durationMs / 1000).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var frameRate = framesPerSecond.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var start = new ProcessStartInfo("ffmpeg") { UseShellExecute = false, RedirectStandardError = true };
        foreach (var argument in new[]
        {
            "-v", "error", "-y", "-f", "lavfi", "-i", $"testsrc2=size=320x240:rate={frameRate}", "-f", "lavfi", "-i", "sine=frequency=440",
            "-t", seconds, "-c:v", "libx264", "-preset", "ultrafast", "-g", "50", "-c:a", "ac3", "-ac", "2", path,
        })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var errors = await process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        process.ExitCode.Should().Be(0, errors);
    }
}
