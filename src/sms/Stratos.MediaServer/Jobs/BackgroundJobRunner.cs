// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Data.Common;
using Stratos.Core.Events;
using Stratos.Core.Jobs;
using Stratos.Core.Jobs.Backfill;
using Stratos.MediaEngine.Running;
using Stratos.MediaServer.Health;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk.Jobs;

namespace Stratos.MediaServer.Jobs;

/// <summary>
/// Runs the background job queue (TRK-01, TRK-05): takes jobs in priority order within the limits (all jobs, analysis
/// concurrency, per kind), runs each with its kind's handler in a scope of its own (with low OS priority for FFmpeg on
/// background analysis when enabled), retries failed ones later, and holds analysis back while a transcode runs, while
/// manually paused, or outside the configured schedule windows.
/// </summary>
/// <remarks>
/// <para>
/// <b>Restarts.</b> At start, jobs left running by a server that stopped without finishing them go back to the queue with
/// their attempt counted. A server that stops normally cancels its jobs and puts them back without counting the attempt.
/// </para>
/// <para>
/// <b>Pausing.</b> While analysis waits for a transcode or outside the schedule windows, running analysis jobs below
/// <see cref="BackgroundJobPriority.High"/> are canceled and go back to the queue (their attempt not counted), and only
/// high-priority analysis starts. A manual "pause all" stops every analysis job, high priority included.
/// </para>
/// <para>
/// <b>Limits.</b> <c>Jobs:MaxConcurrentJobs</c> is the total for all jobs; the schedule's analysis limit only narrows it for
/// analysis kinds.
/// </para>
/// <para>
/// The runner is the plugin host boundary for job handlers: whatever a handler throws counts as a failed attempt and never
/// stops the queue (code-style.md, "Error Handling").
/// </para>
/// </remarks>
/// <param name="store">Keeps the jobs.</param>
/// <param name="schedules">Provides the persisted analysis schedule and overrides.</param>
/// <param name="backfill">Tells whether the analysis backfill still has jobs to queue.</param>
/// <param name="kinds">The kinds the plugins handle.</param>
/// <param name="signal">Wakes the runner when there may be work or the schedule changes.</param>
/// <param name="progress">Keeps the progress of the running jobs.</param>
/// <param name="transcodes">Tells whether a transcode runs.</param>
/// <param name="options">The queue's options.</param>
/// <param name="scopes">Creates a scope per job.</param>
/// <param name="time">The clock.</param>
/// <param name="migrations">Tells when the database is migrated: the runner waits for it.</param>
/// <param name="logger">Writes what goes wrong outside a job.</param>
internal sealed partial class BackgroundJobRunner(
    IBackgroundJobStore store,
    JobScheduleService schedules,
    AnalysisBackfill backfill,
    BackgroundJobKinds kinds,
    BackgroundJobSignal signal,
    BackgroundJobProgress progress,
    ITranscodeActivity transcodes,
    BackgroundJobOptions options,
    IServiceScopeFactory scopes,
    TimeProvider time,
    MigrationState migrations,
    ILogger<BackgroundJobRunner> logger) : BackgroundService
{
    // How often finished jobs are cleared, and the shortest gap between two progress events of one job.
    private static readonly TimeSpan _cleanupInterval = TimeSpan.FromHours(1);
    private static readonly TimeSpan _progressInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _maxRetryDelay = TimeSpan.FromHours(1);

    private readonly ConcurrentDictionary<Guid, RunningJob> _running = new();
    private AnalysisPauseState _pauseState = AnalysisPauseState.Active;

    private readonly Dictionary<string, BackgroundJobKind> _kinds = kinds.All.ToDictionary(kind => kind.Name, StringComparer.Ordinal);

    /// <summary>Gets why analysis waits now, as of the last look.</summary>
    public AnalysisPause Pause => PauseState.Reason;

    /// <summary>Gets the full analysis pause state (reason and end time when known), as of the last look.</summary>
    public AnalysisPauseState PauseState => Volatile.Read(ref _pauseState);

    /// <summary>Gets how long a failed attempt waits before the next one: 1, 2, 4 … minutes, at most an hour.</summary>
    /// <param name="attempts">How many attempts have run.</param>
    /// <returns>The delay.</returns>
    internal static TimeSpan RetryDelay(int attempts) =>
        TimeSpan.FromMinutes(Math.Min(Math.Pow(2, Math.Max(0, attempts - 1)), _maxRetryDelay.TotalMinutes));

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // The host migrates the database after the hosted services start; the queue's table may not exist before.
            while (!migrations.IsCompleted)
            {
                await Task.Delay(options.PollInterval, time, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }

        var requeued = await store.RequeueInterruptedAsync(stoppingToken).ConfigureAwait(false);
        if (requeued > 0)
        {
            LogRequeued(logger, requeued);
        }

        var nextCleanup = DateTimeOffset.MinValue;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var now = time.GetUtcNow();
                    if (now >= nextCleanup)
                    {
                        await store.DeleteFinishedAsync(now - options.KeepFinished, stoppingToken).ConfigureAwait(false);
                        nextCleanup = now + _cleanupInterval;
                    }

                    var schedule = await schedules.GetAsync(stoppingToken).ConfigureAwait(false);
                    UpdatePause(schedule, now);
                    await StartJobsAsync(schedule, now, stoppingToken).ConfigureAwait(false);

                    // An indefinite "run now" override ends once analysis has nothing left at all: no running job, no queued
                    // job (a job waiting for its retry still counts), and nothing more from the backfill.
                    if (schedule.Override is { Kind: JobScheduleOverrideKind.RunNow, Until: null }
                        && PauseState.Reason == AnalysisPause.None
                        && await IsAnalysisDrainedAsync(stoppingToken).ConfigureAwait(false)
                        && await schedules.ClearOverrideAsync(schedule, stoppingToken).ConfigureAwait(false))
                    {
                        var updated = await schedules.GetAsync(stoppingToken).ConfigureAwait(false);
                        UpdatePause(updated, time.GetUtcNow());
                    }
                }
                catch (DbException exception)
                {
                    // The database is away for a moment: the queue waits and looks again, it does not stop the server.
                    LogDatabaseFailed(logger, exception);
                }

                await signal.WaitAsync(options.PollInterval, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The server stops: the running jobs see the same token and go back to the queue.
        }
        finally
        {
            await Task.WhenAll(_running.Values.Select(running => running.Task)).ConfigureAwait(false);
        }
    }

    private void UpdatePause(JobSchedule schedule, DateTimeOffset now)
    {
        var pauseState = BackgroundJobPolicy.Evaluate(options, schedule, transcodes.ActiveTranscodes, now, time.LocalTimeZone);
        var previous = PauseState;
        if (pauseState != previous)
        {
            if (pauseState.Reason != previous.Reason)
            {
                LogPauseChanged(logger, pauseState.Reason);
            }

            Volatile.Write(ref _pauseState, pauseState);
        }

        if (!pauseState.IsPaused)
        {
            return;
        }

        foreach (var running in _running.Values.Where(running => IsPausable(running.Job, pauseState.Reason)))
        {
            running.Interrupt();
        }
    }

    private bool IsAnalysis(string kind) => _kinds.TryGetValue(kind, out var found) && found.IsAnalysis;

    private async Task<bool> IsAnalysisDrainedAsync(CancellationToken cancellationToken)
    {
        if (_running.Values.Any(running => IsAnalysis(running.Job.Kind)) || backfill.HasPendingWork)
        {
            return false;
        }

        string[] analysisKinds = [.. _kinds.Values.Where(kind => kind.IsAnalysis).Select(kind => kind.Name)];
        return analysisKinds.Length == 0 || await store.CountQueuedAsync(analysisKinds, cancellationToken).ConfigureAwait(false) == 0;
    }

    // A manual "pause all" stops every analysis job; the other pauses leave high-priority analysis running.
    private bool IsPausable(BackgroundJob job, AnalysisPause pause) =>
        pause != AnalysisPause.None
        && (job.Priority != BackgroundJobPriority.High || pause == AnalysisPause.PausedUntil)
        && IsAnalysis(job.Kind);

    private async Task StartJobsAsync(JobSchedule schedule, DateTimeOffset now, CancellationToken stoppingToken)
    {
        // Jobs:MaxConcurrentJobs is the total for every kind; the schedule's analysis limit only narrows it for analysis.
        var totalLimit = Math.Max(1, options.MaxConcurrentJobs);
        var analysisLimit = Math.Min(schedule.MaxConcurrentAnalysisJobs, totalLimit);
        var stopsAllAnalysis = PauseState.Reason == AnalysisPause.PausedUntil;

        while (_running.Count < totalLimit)
        {
            var busy = _running.Values.GroupBy(running => running.Job.Kind).ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
            var free = _kinds.Values.Where(kind => busy.GetValueOrDefault(kind.Name) < kind.MaxConcurrency).ToArray();
            var runningAnalysis = _running.Values.Count(running => IsAnalysis(running.Job.Kind));
            var analysisHeld = PauseState.IsPaused || runningAnalysis >= analysisLimit;

            string[] anyPriority = [.. free.Where(kind => !kind.IsAnalysis || !analysisHeld).Select(kind => kind.Name)];
            string[] highOnly = stopsAllAnalysis ? [] : [.. free.Where(kind => kind.IsAnalysis && analysisHeld).Select(kind => kind.Name)];
            if (anyPriority.Length == 0 && highOnly.Length == 0)
            {
                return;
            }

            if (await store.ClaimNextAsync(anyPriority, highOnly, now, stoppingToken).ConfigureAwait(false) is not { } job)
            {
                return;
            }

            var running = new RunningJob(job, CancellationTokenSource.CreateLinkedTokenSource(stoppingToken));
            _running[job.Id] = running;
            running.Task = Task.Run(() => RunJobAsync(running, schedule.LowPriorityFfmpeg), CancellationToken.None);
        }
    }

    private async Task RunJobAsync(RunningJob running, bool lowPriorityFfmpeg)
    {
        var job = running.Job;
        try
        {
            await PublishAsync(job).ConfigureAwait(false);
            BackgroundJobResult result;
            try
            {
                result = await RunHandlerAsync(running, lowPriorityFfmpeg).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (running.Token.IsCancellationRequested)
            {
                await store.ReleaseAsync(job.Id, CancellationToken.None).ConfigureAwait(false);
                LogReleased(logger, job.Id, job.Kind);
                await PublishStoredAsync(job.Id).ConfigureAwait(false);
                return;
            }
            catch (Exception exception)
            {
                // The plugin host boundary: a handler's failure is one failed attempt, never the queue's.
                LogHandlerThrew(logger, exception, job.Id, job.Kind);
                result = BackgroundJobResult.RetryLater(exception.Message);
            }

            var now = time.GetUtcNow();
            if (result.Succeeded)
            {
                await store.CompleteAsync(job.Id, now, CancellationToken.None).ConfigureAwait(false);
            }
            else
            {
                var retryAt = result.Retry && job.Attempts < job.MaxAttempts ? now + RetryDelay(job.Attempts) : (DateTimeOffset?)null;
                await store.FailAsync(job.Id, result.Error ?? "The job failed.", retryAt, now, CancellationToken.None).ConfigureAwait(false);
                LogFailed(logger, job.Id, job.Kind, job.Attempts, retryAt is null);
            }

            await PublishStoredAsync(job.Id).ConfigureAwait(false);
        }
        finally
        {
            _running.TryRemove(job.Id, out _);
            progress.Remove(job.Id);
            running.Dispose();
            signal.Set();
        }
    }

    private async Task<BackgroundJobResult> RunHandlerAsync(RunningJob running, bool lowPriorityFfmpeg)
    {
        var job = running.Job;
        await using var scope = scopes.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetServices<IBackgroundJobHandler>().FirstOrDefault(each => each.Kind == job.Kind);
        if (handler is null)
        {
            // Every claimed kind has a handler; this only happens if the services changed under the runner.
            return BackgroundJobResult.RetryLater($"No handler runs jobs of the kind '{job.Kind}'.");
        }

        var useLowPriority = lowPriorityFfmpeg
            && job.Priority != BackgroundJobPriority.High
            && IsAnalysis(job.Kind);
        using var priorityScope = useLowPriority ? FfmpegExecutionPriority.BeginLowPriority() : null;

        var reporter = new Progress(this, job);
        var context = new BackgroundJobContext(job.Id, job.Kind, job.ItemId, job.Payload, job.Attempts, reporter);
        return await handler.RunAsync(context, running.Token).ConfigureAwait(false);
    }

    private async Task PublishStoredAsync(Guid jobId)
    {
        if (await store.GetByIdAsync(jobId, CancellationToken.None).ConfigureAwait(false) is { } stored)
        {
            await PublishAsync(stored).ConfigureAwait(false);
        }
    }

    private async Task PublishAsync(BackgroundJob job)
    {
        await using var scope = scopes.CreateAsyncScope();
        var events = scope.ServiceProvider.GetRequiredService<IEventPublisher>();
        var dto = job.ToDto(progress.Get(job.Id), IsAnalysis(job.Kind) ? PauseState.ToDto() : null);
        await events.PublishAsync(new BackgroundJobChanged(dto, time.GetUtcNow()), CancellationToken.None).ConfigureAwait(false);
    }

    private void Report(BackgroundJob job, double value)
    {
        progress.Set(job.Id, value);
        if (_running.TryGetValue(job.Id, out var running) && running.ShouldReport(time.GetUtcNow(), _progressInterval))
        {
            _ = PublishAsync(job);
        }
    }

    [LoggerMessage(EventId = 81, Level = LogLevel.Information, Message = "{Count} background jobs that a stop interrupted went back into the queue.")]
    private static partial void LogRequeued(ILogger logger, int count);

    [LoggerMessage(EventId = 82, Level = LogLevel.Information, Message = "Background analysis: {Pause}.")]
    private static partial void LogPauseChanged(ILogger logger, AnalysisPause pause);

    [LoggerMessage(EventId = 83, Level = LogLevel.Warning, Message = "The background job queue could not reach the database; it tries again.")]
    private static partial void LogDatabaseFailed(ILogger logger, Exception exception);

    [LoggerMessage(EventId = 84, Level = LogLevel.Warning, Message = "The handler of background job {JobId} ({Kind}) threw.")]
    private static partial void LogHandlerThrew(ILogger logger, Exception exception, Guid jobId, string kind);

    [LoggerMessage(EventId = 85, Level = LogLevel.Information, Message = "Background job {JobId} ({Kind}) went back into the queue.")]
    private static partial void LogReleased(ILogger logger, Guid jobId, string kind);

    [LoggerMessage(EventId = 86, Level = LogLevel.Warning, Message = "Background job {JobId} ({Kind}) failed attempt {Attempt}; given up: {GivenUp}.")]
    private static partial void LogFailed(ILogger logger, Guid jobId, string kind, int attempt, bool givenUp);

    /// <summary>Passes a handler's progress reports to the runner.</summary>
    private sealed class Progress(BackgroundJobRunner runner, BackgroundJob job) : IProgress<double>
    {
        public void Report(double value) => runner.Report(job, value);
    }

    /// <summary>A job that runs now, with the token that stops it.</summary>
    private sealed class RunningJob(BackgroundJob job, CancellationTokenSource cancellation) : IDisposable
    {
        private long _lastReportTicks;

        public BackgroundJob Job { get; } = job;

        public CancellationToken Token { get; } = cancellation.Token;

        public Task Task { get; set; } = Task.CompletedTask;

        public void Interrupt()
        {
            try
            {
                cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The job ended meanwhile.
            }
        }

        public bool ShouldReport(DateTimeOffset now, TimeSpan interval)
        {
            var last = Interlocked.Read(ref _lastReportTicks);
            return now.UtcTicks - last >= interval.Ticks && Interlocked.CompareExchange(ref _lastReportTicks, now.UtcTicks, last) == last;
        }

        public void Dispose() => cancellation.Dispose();
    }
}
