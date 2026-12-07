// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Options;
using Stratos.Core.Results;

namespace Stratos.MediaServer.Intro;

/// <summary>
/// The <see cref="IFpcalc"/> that starts the real <c>fpcalc</c>: found from <see cref="IntroOptions.FpcalcPath"/> or the
/// <c>PATH</c>, started with an argument list (no shell), standard input closed, output read in full, killed on timeout or
/// cancellation.
/// </summary>
/// <remarks>
/// A failure (non-zero exit, or output that does not parse) and a timeout are logged at Warning with the exit code and the
/// last characters of fpcalc's error output. The audio file's path and folder are replaced in that output first.
/// </remarks>
/// <param name="options">The intro settings.</param>
/// <param name="logger">Receives the failure details.</param>
internal sealed partial class ProcessFpcalc(IOptions<IntroOptions> options, ILogger<ProcessFpcalc> logger) : IFpcalc
{
    private const int MaxStderrCharacters = 500;

    private static readonly string Extension = OperatingSystem.IsWindows() ? ".exe" : string.Empty;

    /// <inheritdoc/>
    public bool IsAvailable() => Locate() is not null;

    /// <inheritdoc/>
    public async Task<Result<Fingerprint>> FingerprintAsync(string audioFile, int lengthSeconds, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(audioFile);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(lengthSeconds);

        if (Locate() is not { } executable)
        {
            return IntroErrors.FpcalcMissing;
        }

        if (!Path.IsPathFullyQualified(audioFile))
        {
            throw new ArgumentException("fpcalc reads an absolute path, so that a name starting with '-' is never an option.", nameof(audioFile));
        }

        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add("-raw");
        start.ArgumentList.Add("-length");
        start.ArgumentList.Add(lengthSeconds.ToString(CultureInfo.InvariantCulture));
        start.ArgumentList.Add(audioFile);

        using var process = new Process { StartInfo = start };
        try
        {
            if (!process.Start())
            {
                return IntroErrors.FpcalcFailed;
            }
        }
        catch (Win32Exception)
        {
            return IntroErrors.FpcalcMissing;
        }

        process.StandardInput.Close();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Max(1, options.Value.FpcalcTimeoutSeconds)));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        var output = process.StandardOutput.ReadToEndAsync(stop.Token);
        var errors = process.StandardError.ReadToEndAsync(stop.Token);
        try
        {
            await process.WaitForExitAsync(stop.Token).ConfigureAwait(false);
            var text = await output.ConfigureAwait(false);
            var stderr = await errors.ConfigureAwait(false);
            if (process.ExitCode == 0 && FpcalcOutput.Parse(text) is { } fingerprint)
            {
                return fingerprint;
            }

            var cleaned = Sanitize(stderr, audioFile);
            LogFailed(logger, process.ExitCode, cleaned);
            return IntroErrors.FpcalcFailedWith($"exit {process.ExitCode}: {FirstLine(cleaned)}");
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            process.Kill(entireProcessTree: true);
            cancellationToken.ThrowIfCancellationRequested();
            LogTimedOut(logger, options.Value.FpcalcTimeoutSeconds);
            return IntroErrors.FpcalcFailedWith($"timed out after {options.Value.FpcalcTimeoutSeconds} s");
        }
    }

    /// <summary>Keeps the last 500 characters of fpcalc's error output, with the audio file's path and folder replaced.</summary>
    /// <param name="stderr">The complete error output.</param>
    /// <param name="audioFile">The audio file fpcalc was given.</param>
    /// <returns>The trimmed tail, with the file shown as <c>&lt;audio&gt;</c> and its folder as <c>&lt;temp&gt;</c>.</returns>
    internal static string Sanitize(string stderr, string audioFile)
    {
        var text = stderr.Replace(audioFile, "<audio>", StringComparison.Ordinal);
        if (Path.GetDirectoryName(audioFile) is { Length: > 0 } folder)
        {
            text = text.Replace(folder, "<temp>", StringComparison.Ordinal);
        }

        text = text.Trim();
        return text.Length > MaxStderrCharacters ? text[^MaxStderrCharacters..] : text;
    }

    /// <summary>Gets the first non-empty line of an already sanitized error output, at most 200 characters.</summary>
    /// <param name="sanitized">The output from <see cref="Sanitize"/>.</param>
    /// <returns>The line, or <c>no error output</c> when there is none.</returns>
    internal static string FirstLine(string sanitized)
    {
        var line = sanitized.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "no error output";
        return line.Length > 200 ? line[..200] : line;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "fpcalc failed with exit code {ExitCode}. Last stderr: {Stderr}")]
    private static partial void LogFailed(ILogger logger, int exitCode, string stderr);

    [LoggerMessage(Level = LogLevel.Warning, Message = "fpcalc timed out after {TimeoutSeconds} s and was killed.")]
    private static partial void LogTimedOut(ILogger logger, int timeoutSeconds);

    private string? Locate()
    {
        if (!string.IsNullOrWhiteSpace(options.Value.FpcalcPath))
        {
            return File.Exists(options.Value.FpcalcPath) ? options.Value.FpcalcPath : null;
        }

        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var candidate = Path.Combine(directory, "fpcalc" + Extension);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }
}
