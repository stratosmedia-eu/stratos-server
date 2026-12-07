// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.Core.Events;
using Stratos.Core.Jobs;
using Stratos.MediaEngine.Running;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk.Jobs;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Jobs;

/// <summary>
/// Integration tests for the TRK-05 background job schedule API, pause/run-now overrides, concurrency limits,
/// low-priority FFmpeg ambient scope, and D-37 admin-listener enforcement.
/// </summary>
public sealed class JobScheduleEndpointsTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies GET/PUT /api/v1/system/jobs/schedule: defaults, overlap merging, validation errors, and D-37 admin-listener enforcement.</summary>
    [Fact]
    public async Task Schedule_GetAndPut_ReturnsDefaultsMergesOverlapsAndEnforcesAdminPort()
    {
        // Arrange
        using var host = TestHost.Create("--Jobs:PollInterval=00:00:00.050");
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var tokens = await running.SignInAsAdminAsync(Cancel);
        var adminPort = running.App.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value.HttpPort;
        using var media = CreateClient(running.Client.BaseAddress!, tokens.AccessToken);
        using var admin = CreateClient(new Uri($"http://127.0.0.1:{adminPort}"), tokens.AccessToken);

        // Act: D-37 check — media port answers 404, admin port answers 200.
        using var onMedia = await media.GetAsync("/api/v1/system/jobs/schedule", Cancel);
        using var initialResp = await admin.GetAsync("/api/v1/system/jobs/schedule", Cancel);
        var initial = await initialResp.Content.ReadFromJsonAsync<JobScheduleDto>(StratosJson.Options, Cancel);

        // PUT with overlapping windows.
        var update = new UpdateJobScheduleRequest
        {
            Windows =
            [
                new JobScheduleWindowDto { Days = [ScheduleDay.Monday, ScheduleDay.Tuesday], Start = "04:00", End = "06:00" },
                new JobScheduleWindowDto { Days = [ScheduleDay.Monday, ScheduleDay.Tuesday], Start = "05:00", End = "08:00" },
            ],
            MaxConcurrentAnalysisJobs = 3,
            LowPriorityFfmpeg = false,
        };
        using var putResp = await admin.PutAsJsonAsync("/api/v1/system/jobs/schedule", update, StratosJson.Options, Cancel);
        var saved = await putResp.Content.ReadFromJsonAsync<JobScheduleDto>(StratosJson.Options, Cancel);

        // PUT with invalid window (start == end) and out-of-range concurrency.
        var bad = new UpdateJobScheduleRequest
        {
            Windows = [new JobScheduleWindowDto { Days = [ScheduleDay.Monday], Start = "04:00", End = "04:00" }],
            MaxConcurrentAnalysisJobs = 0,
            LowPriorityFfmpeg = true,
        };
        using var badResp = await admin.PutAsJsonAsync("/api/v1/system/jobs/schedule", bad, StratosJson.Options, Cancel);

        // Assert
        onMedia.StatusCode.Should().Be(HttpStatusCode.NotFound);
        initialResp.StatusCode.Should().Be(HttpStatusCode.OK);
        initial!.MaxConcurrentAnalysisJobs.Should().Be(1);
        initial.LowPriorityFfmpeg.Should().BeTrue();
        initial.Windows.Should().HaveCount(2);

        putResp.StatusCode.Should().Be(HttpStatusCode.OK);
        saved!.MaxConcurrentAnalysisJobs.Should().Be(3);
        saved.LowPriorityFfmpeg.Should().BeFalse();
        saved.Windows.Should().ContainSingle().Which.Should().BeEquivalentTo(new JobScheduleWindowDto
        {
            Days = [ScheduleDay.Monday, ScheduleDay.Tuesday],
            Start = "04:00",
            End = "08:00",
        });

        badResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// Verifies TRK-05 acceptance: POST /api/v1/system/jobs/pause stops a running low-priority analysis job without
    /// consuming an attempt, surfaces the pause reason in GET /api/v1/system/jobs and JobProgress, and resumes once
    /// the pause deadline passes.
    /// </summary>
    [Fact]
    public async Task PauseUntil_StopsRunningAnalysisPublishesPauseAndResumesAfterDeadline()
    {
        // Arrange
        var started = new TaskCompletionSource();
        var events = new RecordingJobEvents();
        var handler = new TestJobHandler("test.pause");
        handler.Run = async (context, token) =>
        {
            if (handler.Runs.Count(run => run.JobId == context.JobId) == 1)
            {
                started.TrySetResult();
                await Task.Delay(System.Threading.Timeout.InfiniteTimeSpan, token);
            }

            return BackgroundJobResult.Success;
        };

        using var host = TestHost.Create("--Jobs:PollInterval=00:00:00.050");
        host.Builder.Services.AddSingleton<IBackgroundJobHandler>(handler);
        host.Builder.Services.AddSingleton<IEventSubscriber<BackgroundJobChanged>>(events);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        await AllowAllDayAsync(running, maxConcurrentAnalysis: 1, lowPriorityFfmpeg: true);

        var queue = running.App.Services.GetRequiredService<IBackgroundJobQueue>();
        var id = await queue.EnqueueAsync(new BackgroundJobRequest("test.pause", Priority: BackgroundJobPriority.Low), Cancel);
        await started.Task.WaitAsync(Timeout, Cancel);

        // Act: pause for 1 second.
        var pauseUntil = TimeProvider.System.GetUtcNow().AddSeconds(1);
        using var pauseResp = await running.Client.PostAsJsonAsync("/api/v1/system/jobs/pause", new PauseJobsRequest(pauseUntil), StratosJson.Options, Cancel);
        pauseResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var pausedJob = await WaitForAsync(running, id, job => job.State == BackgroundJobState.Queued);
        var listWhilePaused = await running.Client.GetFromJsonAsync<BackgroundJobListDto>("/api/v1/system/jobs", StratosJson.Options, Cancel);

        // Wait for the pause deadline to expire and the job to finish.
        var finished = await WaitForAsync(running, id, job => job.State == BackgroundJobState.Succeeded);

        // Assert
        pausedJob.Attempts.Should().Be(0, "pausing does not consume an attempt");
        listWhilePaused!.Pause.Should().NotBeNull();
        listWhilePaused.Pause!.Reason.Should().Be(AnalysisPauseReason.PausedUntil);
        events.Received.Should().Contain(e => e.Job.Id == id && e.Job.Pause != null && e.Job.Pause.Reason == AnalysisPauseReason.PausedUntil);
        finished.Attempts.Should().Be(1);
        handler.Runs.Count(run => run.JobId == id).Should().Be(2);
    }

    /// <summary>Verifies POST /api/v1/system/jobs/run-now overrides an empty schedule, runs queued analysis, and clears once the queue empties.</summary>
    [Fact]
    public async Task RunNow_OutsideSchedule_RunsQueuedAnalysisAndClearsWhenDrained()
    {
        // Arrange: empty windows => always outside schedule.
        var handler = new TestJobHandler("test.runnow");
        using var host = TestHost.Create("--Jobs:PollInterval=00:00:00.050");
        host.Builder.Services.AddSingleton<IBackgroundJobHandler>(handler);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        await running.App.Services.GetRequiredService<JobScheduleService>().UpdateAsync([], 1, true, Cancel);

        var queue = running.App.Services.GetRequiredService<IBackgroundJobQueue>();
        var id = await queue.EnqueueAsync(new BackgroundJobRequest("test.runnow", Priority: BackgroundJobPriority.Low), Cancel);

        // Verify GET /api/v1/system/jobs reports outsideWindow while queued.
        var before = await running.Client.GetFromJsonAsync<BackgroundJobListDto>("/api/v1/system/jobs", StratosJson.Options, Cancel);
        before!.Pause.Should().NotBeNull();
        before.Pause!.Reason.Should().Be(AnalysisPauseReason.OutsideWindow);

        // Act: trigger run-now until queue empties (no until).
        using var runNowResp = await running.Client.PostAsJsonAsync("/api/v1/system/jobs/run-now", new RunNowRequest(null), StratosJson.Options, Cancel);
        runNowResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var done = await WaitForAsync(running, id, job => job.State == BackgroundJobState.Succeeded);

        // Wait briefly for the runner to clear the drained indefinite override.
        var cleared = await WaitUntilAsync(async () =>
        {
            var schedule = await running.Client.GetFromJsonAsync<JobScheduleDto>("/api/v1/system/jobs/schedule", StratosJson.Options, Cancel);
            return schedule?.Override is null;
        });

        // Assert
        done.Attempts.Should().Be(1);
        cleared.Should().BeTrue("an indefinite run-now override clears once the analysis queue empties");
    }

    /// <summary>Verifies that MaxConcurrentAnalysisJobs caps parallel analysis and LowPriorityFfmpeg sets FfmpegExecutionPriority.IsLowPriority for low-priority analysis only.</summary>
    [Fact]
    public async Task ConcurrencyAndLowPriority_RespectsScheduleSettings()
    {
        // Arrange
        var active = 0;
        var maxObserved = 0;
        var lowPriorityFlags = new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);
        var firstEntered = new TaskCompletionSource();
        var releaseFirst = new TaskCompletionSource();

        var handlerA = new TestJobHandler("test.a");
        var handlerB = new TestJobHandler("test.b");
        handlerA.Run = async (context, token) =>
        {
            lowPriorityFlags[context.Payload ?? "a"] = FfmpegExecutionPriority.IsLowPriority;
            var now = Interlocked.Increment(ref active);
            maxObserved = Math.Max(maxObserved, now);
            try
            {
                if (context.Payload == "hold")
                {
                    firstEntered.TrySetResult();
                    await releaseFirst.Task.WaitAsync(token);
                }

                return BackgroundJobResult.Success;
            }
            finally
            {
                Interlocked.Decrement(ref active);
            }
        };
        handlerB.Run = (context, _) =>
        {
            lowPriorityFlags[context.Payload ?? "b"] = FfmpegExecutionPriority.IsLowPriority;

            // The high-priority job may run beside the held low-priority one; only the low-priority jobs count against the cap.
            if (context.Payload != "high-b")
            {
                var now = Interlocked.Increment(ref active);
                maxObserved = Math.Max(maxObserved, now);
                Interlocked.Decrement(ref active);
            }

            return Task.FromResult(BackgroundJobResult.Success);
        };

        using var host = TestHost.Create("--Jobs:PollInterval=00:00:00.050");
        host.Builder.Services.AddSingleton<IBackgroundJobHandler>(handlerA);
        host.Builder.Services.AddSingleton<IBackgroundJobHandler>(handlerB);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await StratosHost.MigrateAsync(running.App, Cancel);
        await AllowAllDayAsync(running, maxConcurrentAnalysis: 1, lowPriorityFfmpeg: true);

        var queue = running.App.Services.GetRequiredService<IBackgroundJobQueue>();

        // Act: enqueue low-priority A (holds) and low-priority B; with MaxConcurrentAnalysisJobs = 1, B must wait for A.
        var jobA = await queue.EnqueueAsync(new BackgroundJobRequest("test.a", Priority: BackgroundJobPriority.Low, Payload: "hold"), Cancel);
        await firstEntered.Task.WaitAsync(Timeout, Cancel);
        var jobB = await queue.EnqueueAsync(new BackgroundJobRequest("test.b", Priority: BackgroundJobPriority.Low, Payload: "low-b"), Cancel);

        // High-priority analysis still runs immediately and NOT at low priority.
        var jobHigh = await queue.EnqueueAsync(new BackgroundJobRequest("test.b", Priority: BackgroundJobPriority.High, Payload: "high-b"), Cancel);
        await WaitForAsync(running, jobHigh, job => job.State == BackgroundJobState.Succeeded);

        // B (low) should still be queued while A holds the single analysis slot.
        var bWhileHeld = (await running.App.Services.GetRequiredService<IBackgroundJobStore>().GetByIdAsync(jobB, Cancel))!;
        releaseFirst.SetResult();
        await WaitForAsync(running, jobA, job => job.State == BackgroundJobState.Succeeded);
        await WaitForAsync(running, jobB, job => job.State == BackgroundJobState.Succeeded);

        // Assert
        bWhileHeld.State.Should().Be(BackgroundJobState.Queued);
        maxObserved.Should().Be(1, "MaxConcurrentAnalysisJobs = 1 never lets two low-priority analysis jobs run together");
        lowPriorityFlags["hold"].Should().BeTrue("low-priority analysis runs with low FFmpeg priority");
        lowPriorityFlags["low-b"].Should().BeTrue("low-priority analysis runs with low FFmpeg priority");
        lowPriorityFlags["high-b"].Should().BeFalse("high-priority viewer-facing analysis runs at normal priority");
    }

    /// <summary>Verifies L6 and L7 on PUT: a null window is a 400 (not a 500), 00:00 to 00:00 is accepted as one whole-day window, and an empty window list is accepted.</summary>
    [Fact]
    public async Task Schedule_Put_NullWindowIsBadRequestAndMidnightToMidnightIsAllDay()
    {
        // Arrange
        using var host = TestHost.Create("--Jobs:PollInterval=00:00:00.050");
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var tokens = await running.SignInAsAdminAsync(Cancel);
        var adminPort = running.App.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value.HttpPort;
        using var admin = CreateClient(new Uri($"http://127.0.0.1:{adminPort}"), tokens.AccessToken);

        // Act
        using var nullWindow = await admin.PutAsync(
            "/api/v1/system/jobs/schedule",
            new StringContent("""{"windows":[null],"maxConcurrentAnalysisJobs":1,"lowPriorityFfmpeg":true}""", System.Text.Encoding.UTF8, "application/json"),
            Cancel);
        var wholeDayRequest = new UpdateJobScheduleRequest
        {
            Windows = [new JobScheduleWindowDto { Days = [ScheduleDay.Monday, ScheduleDay.Sunday], Start = "00:00", End = "00:00" }],
            MaxConcurrentAnalysisJobs = 2,
            LowPriorityFfmpeg = true,
        };
        using var wholeDayResponse = await admin.PutAsJsonAsync("/api/v1/system/jobs/schedule", wholeDayRequest, StratosJson.Options, Cancel);
        var wholeDay = await wholeDayResponse.Content.ReadFromJsonAsync<JobScheduleDto>(StratosJson.Options, Cancel);
        var emptyRequest = new UpdateJobScheduleRequest { Windows = [], MaxConcurrentAnalysisJobs = 1, LowPriorityFfmpeg = true };
        using var emptyResponse = await admin.PutAsJsonAsync("/api/v1/system/jobs/schedule", emptyRequest, StratosJson.Options, Cancel);

        // Assert
        nullWindow.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        wholeDayResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        wholeDay!.Windows.Should().ContainSingle().Which.Should().BeEquivalentTo(new JobScheduleWindowDto
        {
            Days = [ScheduleDay.Monday, ScheduleDay.Sunday],
            Start = "00:00",
            End = "00:00",
        });
        emptyResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// Verifies M1: an indefinite run-now is not cleared while a queued analysis job still waits for its retry (a future
    /// not-before time), even though no job can be claimed right now.
    /// </summary>
    [Fact]
    public async Task RunNow_JobWaitingForRetry_KeepsTheOverride()
    {
        // Arrange: the first attempt asks for a retry later (one minute), so the job sits queued with a future not-before.
        var handler = new TestJobHandler("test.retry");
        handler.Run = (_, _) => Task.FromResult(BackgroundJobResult.RetryLater("try again"));
        using var host = TestHost.Create("--Jobs:PollInterval=00:00:00.050");
        host.Builder.Services.AddSingleton<IBackgroundJobHandler>(handler);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        await running.App.Services.GetRequiredService<JobScheduleService>().UpdateAsync([], 1, true, Cancel);

        var queue = running.App.Services.GetRequiredService<IBackgroundJobQueue>();
        var id = await queue.EnqueueAsync(new BackgroundJobRequest("test.retry", Priority: BackgroundJobPriority.Low), Cancel);

        // Act
        using var runNowResponse = await running.Client.PostAsJsonAsync("/api/v1/system/jobs/run-now", new RunNowRequest(null), StratosJson.Options, Cancel);
        var waiting = await WaitForAsync(running, id, job => job is { State: BackgroundJobState.Queued, Attempts: 1 });
        await Task.Delay(TimeSpan.FromMilliseconds(600), Cancel);
        var schedule = await running.Client.GetFromJsonAsync<JobScheduleDto>("/api/v1/system/jobs/schedule", StratosJson.Options, Cancel);

        // Assert
        runNowResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        waiting.NotBefore.Should().BeAfter(TimeProvider.System.GetUtcNow());
        schedule!.Override.Should().NotBeNull("a job still waits for its retry, so the queue is not drained");
        schedule.Override!.Mode.Should().Be(JobScheduleOverrideMode.RunNow);
    }

    /// <summary>
    /// Verifies M3: "pause all" stops high-priority analysis too: a running high-priority job goes back to the queue without
    /// using an attempt, a queued one does not start, and the job list shows the pause only on analysis jobs (L4).
    /// </summary>
    [Fact]
    public async Task PauseUntil_HighPriorityAnalysis_IsStoppedAndNotStarted()
    {
        // Arrange
        var started = new TaskCompletionSource();
        var runner = new TestJobHandler("test.highrun");
        runner.Run = async (_, token) =>
        {
            started.TrySetResult();
            await Task.Delay(System.Threading.Timeout.InfiniteTimeSpan, token);
            return BackgroundJobResult.Success;
        };
        var waiter = new TestJobHandler("test.highwait");
        var plain = new TestJobHandler("test.plain", isAnalysis: false);

        using var host = TestHost.Create("--Jobs:PollInterval=00:00:00.050");
        host.Builder.Services.AddSingleton<IBackgroundJobHandler>(runner);
        host.Builder.Services.AddSingleton<IBackgroundJobHandler>(waiter);
        host.Builder.Services.AddSingleton<IBackgroundJobHandler>(plain);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        await AllowAllDayAsync(running, maxConcurrentAnalysis: 2, lowPriorityFfmpeg: true);

        var queue = running.App.Services.GetRequiredService<IBackgroundJobQueue>();
        var runningId = await queue.EnqueueAsync(new BackgroundJobRequest("test.highrun", Priority: BackgroundJobPriority.High), Cancel);
        await started.Task.WaitAsync(Timeout, Cancel);

        // Act
        using var pauseResponse = await running.Client.PostAsJsonAsync("/api/v1/system/jobs/pause", new PauseJobsRequest(TimeProvider.System.GetUtcNow().AddHours(1)), StratosJson.Options, Cancel);
        var released = await WaitForAsync(running, runningId, job => job.State == BackgroundJobState.Queued);
        var waitingId = await queue.EnqueueAsync(new BackgroundJobRequest("test.highwait", Priority: BackgroundJobPriority.High), Cancel);
        var plainId = await queue.EnqueueAsync(new BackgroundJobRequest("test.plain", Priority: BackgroundJobPriority.Low), Cancel);
        await WaitForAsync(running, plainId, job => job.State == BackgroundJobState.Succeeded);
        await Task.Delay(TimeSpan.FromMilliseconds(500), Cancel);
        var waiting = (await running.App.Services.GetRequiredService<IBackgroundJobStore>().GetByIdAsync(waitingId, Cancel))!;
        var list = await running.Client.GetFromJsonAsync<BackgroundJobListDto>("/api/v1/system/jobs", StratosJson.Options, Cancel);

        // Assert
        pauseResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        released.Attempts.Should().Be(0, "pausing does not consume an attempt");
        waiting.State.Should().Be(BackgroundJobState.Queued);
        waiter.Runs.Should().BeEmpty("a manual pause stops high-priority analysis as well");
        runner.Runs.Count(run => run.JobId == runningId).Should().Be(1);
        list!.Items.Single(job => job.Id == waitingId).Pause.Should().NotBeNull();
        list.Items.Single(job => job.Id == plainId).Pause.Should().BeNull("only analysis jobs wait for the pause");
    }

    /// <summary>Verifies M4: <c>Jobs:MaxConcurrentJobs</c> stays the total; an analysis limit of 16 never lifts it.</summary>
    [Fact]
    public async Task MaxConcurrentJobs_StaysTheTotal_EvenWithAHigherAnalysisLimit()
    {
        // Arrange
        var active = 0;
        var maxObserved = 0;
        var release = new TaskCompletionSource();
        var twoRunning = new TaskCompletionSource();
        async Task<BackgroundJobResult> Hold(BackgroundJobContext context, CancellationToken token)
        {
            var now = Interlocked.Increment(ref active);
            maxObserved = Math.Max(maxObserved, now);
            if (now >= 2)
            {
                twoRunning.TrySetResult();
            }

            try
            {
                await release.Task.WaitAsync(token);
                return BackgroundJobResult.Success;
            }
            finally
            {
                Interlocked.Decrement(ref active);
            }
        }

        var handlers = new[] { new TestJobHandler("test.t1") { Run = Hold }, new TestJobHandler("test.t2") { Run = Hold }, new TestJobHandler("test.t3") { Run = Hold } };
        using var host = TestHost.Create("--Jobs:PollInterval=00:00:00.050", "--Jobs:MaxConcurrentJobs=2");
        foreach (var handler in handlers)
        {
            host.Builder.Services.AddSingleton<IBackgroundJobHandler>(handler);
        }

        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        await AllowAllDayAsync(running, maxConcurrentAnalysis: 16, lowPriorityFfmpeg: true);
        var queue = running.App.Services.GetRequiredService<IBackgroundJobQueue>();

        // Act
        var ids = new List<Guid>();
        foreach (var handler in handlers)
        {
            ids.Add(await queue.EnqueueAsync(new BackgroundJobRequest(handler.Kind, Priority: BackgroundJobPriority.Low), Cancel));
        }

        await twoRunning.Task.WaitAsync(Timeout, Cancel);
        await Task.Delay(TimeSpan.FromMilliseconds(500), Cancel);
        var observedWhileHeld = maxObserved;
        release.SetResult();
        foreach (var id in ids)
        {
            await WaitForAsync(running, id, job => job.State == BackgroundJobState.Succeeded);
        }

        // Assert
        observedWhileHeld.Should().Be(2);
        maxObserved.Should().Be(2);
    }

    private static async Task AllowAllDayAsync(RunningHost running, int maxConcurrentAnalysis, bool lowPriorityFfmpeg) =>
        _ = await running.App.Services.GetRequiredService<JobScheduleService>().UpdateAsync(
            [new JobScheduleWindow(ScheduleDays.EveryDay, TimeOnly.MinValue, TimeOnly.MinValue)],
            maxConcurrentAnalysis,
            lowPriorityFfmpeg,
            Cancel);

    private static HttpClient CreateClient(Uri baseAddress, string token)
    {
        var client = new HttpClient { BaseAddress = baseAddress };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<BackgroundJob> WaitForAsync(RunningHost running, Guid id, Func<BackgroundJob, bool> condition)
    {
        var store = running.App.Services.GetRequiredService<IBackgroundJobStore>();
        var deadline = TimeProvider.System.GetUtcNow() + Timeout;
        while (true)
        {
            var job = (await store.GetByIdAsync(id, Cancel))!;
            if (condition(job))
            {
                return job;
            }

            if (TimeProvider.System.GetUtcNow() > deadline)
            {
                throw new TimeoutException($"Job {id} stayed {job.State} with {job.Attempts} attempts.");
            }

            await Task.Delay(25, Cancel);
        }
    }

    private static async Task<bool> WaitUntilAsync(Func<Task<bool>> predicate)
    {
        var deadline = TimeProvider.System.GetUtcNow() + Timeout;
        while (TimeProvider.System.GetUtcNow() <= deadline)
        {
            if (await predicate())
            {
                return true;
            }

            await Task.Delay(25, Cancel);
        }

        return false;
    }

    private sealed class RecordingJobEvents : IEventSubscriber<BackgroundJobChanged>
    {
        public ConcurrentQueue<BackgroundJobChanged> Received { get; } = new();

        public Task HandleAsync(BackgroundJobChanged domainEvent, CancellationToken cancellationToken = default)
        {
            Received.Enqueue(domainEvent);
            return Task.CompletedTask;
        }
    }
}
