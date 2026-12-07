// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Stratos.Core.Ffmpeg;
using Stratos.Core.Results;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Ffmpeg;

namespace Stratos.MediaEngine.Running;

/// <summary>Runs FFmpeg commands with the discovered toolchain, the concurrency limit, and the time limits.</summary>
/// <param name="provider">The FFmpeg found at start-up (ENG-01).</param>
/// <param name="limiter">The slots per pool.</param>
/// <param name="runnerOptions">The default time limits.</param>
/// <param name="logger">Receives the command at debug level and FFmpeg's error output when a run fails, both without job tokens.</param>
/// <param name="sme">Decides whether the calls go through <c>sme</c> (ENG-SME-01); <see langword="null"/> means FFmpeg directly.</param>
internal sealed partial class FfmpegRunner(
    IFfmpegProvider provider,
    FfmpegLimiter limiter,
    IOptions<FfmpegRunnerOptions> runnerOptions,
    ILogger<FfmpegRunner> logger,
    SmeSelector? sme = null) : IFfmpegRunner
{
    /// <summary>Gets or sets a callback that receives each process ID once it runs. Only tests set it.</summary>
    internal Action<int>? OnStarted { get; set; }

    // The fallback arguments logged in this process (D12): one line per distinct args hash.
    private static readonly SmeFallbackLog SeenFallbacks = new();

    /// <inheritdoc/>
    public async Task<Result<FfmpegOutput>> RunAsync(FfmpegCommand command, FfmpegRunOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var run = options ?? new FfmpegRunOptions();

        var toolchain = (await provider.GetAsync(cancellationToken).ConfigureAwait(false)).Toolchain;
        if (toolchain is null)
        {
            return FfmpegErrors.Unavailable;
        }

        using var slot = await limiter.AcquireAsync(command.Kind, run.SlotWait, cancellationToken).ConfigureAwait(false);
        if (slot is null)
        {
            return FfmpegErrors.Busy;
        }

        var parser = command.ReportsProgress && run.Progress is { } progress ? new FfmpegProgressParser(progress.Report) : null;
        var launch = new ProcessLaunch(command.Tool == FfmpegTool.Ffmpeg ? toolchain.FfmpegPath : toolchain.FfprobePath, command.Arguments)
        {
            Timeout = run.Timeout ?? DefaultTimeout(command.Kind),

            // Progress lines are parsed, or dropped when nobody listens; they are never kept as output.
            OnStandardOutputLine = command.ReportsProgress ? parser is null ? static _ => { } : parser.Feed : null,
            OnStarted = OnStarted,
            LowPriority = run.LowPriority ?? FfmpegExecutionPriority.IsLowPriority,
        };

        LogStarting(command);
        var result = await RunThroughEngineAsync(command, launch, toolchain, run.DirectFfmpeg, cancellationToken).ConfigureAwait(false);
        var errorTail = command.Redact(result.StandardErrorTail).Trim();
        switch (result.Outcome)
        {
            case ProcessOutcome.NotStarted:
                LogNotStarted(run.FailureLogLevel ?? LogLevel.Warning, command.Tool);
                return FfmpegErrors.StartFailed;
            case ProcessOutcome.TimedOut:
                LogTimedOut(run.FailureLogLevel ?? LogLevel.Warning, command.Tool, launch.Timeout, errorTail);
                return FfmpegErrors.TimedOut;
            case ProcessOutcome.Exited when result.ExitCode == 0:
                return new FfmpegOutput(result.StandardOutput, result.StandardOutputTruncated, errorTail);
            default:
                var exitCode = result.ExitCode ?? -1;
                LogFailed(run.FailureLogLevel ?? LogLevel.Warning, command.Tool, exitCode, errorTail);
                return FfmpegErrors.Failed(exitCode);
        }
    }

    // sme gets the command line FFmpeg would get (ffprobe's as "sme probe ..."), the underlying programs by environment, and a
    // report file to say whether it served the run or handed it on. A report file is read once and deleted (ENG-SME-01).
    private async Task<ProcessRun> RunThroughEngineAsync(FfmpegCommand command, ProcessLaunch direct, FfmpegToolchain toolchain, bool skipSme, CancellationToken cancellationToken)
    {
        var engine = sme is null || skipSme ? null : await sme.GetAsync(cancellationToken).ConfigureAwait(false);
        if (engine is null)
        {
            return await ProcessExecutor.RunAsync(direct, cancellationToken).ConfigureAwait(false);
        }

        var reportPath = Path.Combine(Path.GetTempPath(), $"stratos-sme-{Guid.NewGuid():N}.jsonl");
        var viaSme = direct with
        {
            Executable = engine.Path,
            Arguments = command.Tool == FfmpegTool.Ffmpeg ? direct.Arguments : ["probe", .. direct.Arguments],
            Environment = new Dictionary<string, string>
            {
                ["SME_FFMPEG_PATH"] = toolchain.FfmpegPath,
                ["SME_FFPROBE_PATH"] = toolchain.FfprobePath,
                ["SME_REPORT"] = reportPath,
            },
        };
        try
        {
            var result = await ProcessExecutor.RunAsync(viaSme, cancellationToken).ConfigureAwait(false);
            if (result.Outcome == ProcessOutcome.NotStarted)
            {
                LogSmeNotStarted(engine.Path);
                return await ProcessExecutor.RunAsync(direct, cancellationToken).ConfigureAwait(false);
            }

            LogEngine(command.Kind, ReadReport(reportPath) is { } report ? Describe(report) : "sme (no report)", engine.Version);
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A run its caller stopped (a seek, a client that left) still gets its outcome logged, marked as stopped.
            if (ReadReport(reportPath) is { } stopped)
            {
                var outcome = Describe(stopped);
                LogEngineStopped(command.Kind, outcome, engine.Version);
            }

            throw;
        }
        finally
        {
            if (ReadLastReportLine(reportPath) is { } reportLine)
            {
                LogReportLine(command.Kind, reportLine);
            }

            LogFallbacks(command.Kind, reportPath, direct.Arguments);

            TryDelete(reportPath);
        }
    }

    // Each argument list sme handed to FFmpeg is logged once per process start, redacted (D12).
    private void LogFallbacks(FfmpegJobKind kind, string reportPath, IReadOnlyList<string> arguments)
    {
        string text;
        try
        {
            if (!File.Exists(reportPath))
            {
                return;
            }

            text = File.ReadAllText(reportPath);
        }
        catch (IOException)
        {
            return;
        }

        foreach (var hash in SmeFallbackLog.FallbackHashes(text))
        {
            if (!SeenFallbacks.TryMark(hash))
            {
                continue;
            }

            // Redacted once per distinct hash, so the cost is bounded by the fallbacks seen, not by the runs.
            var redacted = ArgumentRedactor.Redact(arguments);
            LogFallbackArguments(kind, hash, redacted);
        }
    }

    private static SmeReport? ReadReport(string path)
    {
        try
        {
            return File.Exists(path) ? SmeReport.Parse(File.ReadAllText(path)) : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// The report's last line, cut before its first <c>/</c> or <c>=</c>. The line holds codes and option names only, but a
    /// path or a value could still follow one of those characters, so only the part before it is kept and logged.
    /// </summary>
    /// <returns>The kept part of the last non-empty line, or <c>null</c> when there is no report.</returns>
    private static string? ReadLastReportLine(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var last = File.ReadAllLines(path).LastOrDefault(line => line.Length > 0);
            if (last is null)
            {
                return null;
            }

            var cut = last.IndexOfAny(['/', '=']);
            return cut < 0 ? last : last[..cut];
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static string Describe(SmeReport report) =>
        report.Served ? $"sme served ({report.Family ?? "unnamed"})" : $"sme handed to FFmpeg ({report.Family ?? "unnamed"}: {report.Reason ?? "no reason given"})";

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // A temporary file that stays is harmless; the temp folder is cleaned by the system.
        }
    }

    private TimeSpan DefaultTimeout(FfmpegJobKind kind)
    {
        var seconds = kind == FfmpegJobKind.Probe ? runnerOptions.Value.ProbeTimeoutSeconds : runnerOptions.Value.TranscodeTimeoutSeconds;
        return seconds > 0 ? TimeSpan.FromSeconds(seconds) : Timeout.InfiniteTimeSpan;
    }

    // The command's ToString() leaves the job tokens out, and only runs when debug logging is on.
    [LoggerMessage(EventId = 2201, Level = LogLevel.Debug, Message = "Starting {Command}")]
    private partial void LogStarting(FfmpegCommand command);

    [LoggerMessage(EventId = 2205, Level = LogLevel.Information, Message = "{Kind} run: {Engine} (sme {Version})")]
    private partial void LogEngine(FfmpegJobKind kind, string engine, string version);

    [LoggerMessage(EventId = 2207, Level = LogLevel.Information, Message = "{Kind} run: {Engine} (stopped) (sme {Version})")]
    private partial void LogEngineStopped(FfmpegJobKind kind, string engine, string version);

    [LoggerMessage(EventId = 2208, Level = LogLevel.Information, Message = "{Kind} sme report line: {ReportLine}")]
    private partial void LogReportLine(FfmpegJobKind kind, string reportLine);

    [LoggerMessage(EventId = 2209, Level = LogLevel.Information, Message = "{Kind} sme fallback {ArgsHash}: {Arguments}")]
    private partial void LogFallbackArguments(FfmpegJobKind kind, string argsHash, string arguments);

    [LoggerMessage(EventId = 2206, Level = LogLevel.Warning, Message = "sme at {Path} could not be started for this run; FFmpeg is called directly")]
    private partial void LogSmeNotStarted(string path);

    [LoggerMessage(EventId = 2202, Message = "{Tool} could not be started, although it was found at start-up")]
    private partial void LogNotStarted(LogLevel level, FfmpegTool tool);

    [LoggerMessage(EventId = 2203, Message = "{Tool} took longer than {Timeout} and was stopped. Its last output: {ErrorOutput}")]
    private partial void LogTimedOut(LogLevel level, FfmpegTool tool, TimeSpan? timeout, string errorOutput);

    [LoggerMessage(EventId = 2204, Message = "{Tool} ended with exit code {ExitCode}. Its last output: {ErrorOutput}")]
    private partial void LogFailed(LogLevel level, FfmpegTool tool, int exitCode, string errorOutput);
}
