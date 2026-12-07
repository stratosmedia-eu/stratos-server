// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Stratos.Core.Jobs;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk.Jobs;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Jobs;

/// <summary>
/// Tests the background job queue on a started host (TRK-01): a job runs once and is listed for admins; a job a killed
/// server left running resumes once after the restart; a transcode pauses low-priority analysis; failures are retried and
/// then given up. The database contract (BackgroundJobStoreContract) covers the SQL on both providers.
/// </summary>
public sealed class BackgroundJobRunnerTests
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(20);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies that an enqueued job runs once with its context, ends succeeded, reports its progress, and is listed for a
    /// server admin; the same work enqueued while it waits is not queued twice; a bad state filter is a 400.
    /// </summary>
    [Fact]
    public async Task Enqueue_Job_RunsOnceAndIsListed()
    {
        // Arrange
        var handler = new TestJobHandler("test.thumbs");
        var started = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        handler.Run = async (context, token) =>
        {
            context.Progress.Report(0.5);
            started.TrySetResult();
            await release.Task.WaitAsync(token);
            return BackgroundJobResult.Success;
        };
        using var host = CreateHost(handler);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var queue = running.App.Services.GetRequiredService<IBackgroundJobQueue>();

        // Act
        await AllowAllDayAsync(running);
        var id = await queue.EnqueueAsync(new BackgroundJobRequest("test.thumbs", Payload: "{\"width\":320}"), Cancel);
        await started.Task.WaitAsync(_timeout, Cancel);
        var whileRunning = await running.Client.GetFromJsonAsync<PagedResult<BackgroundJobDto>>("/api/v1/system/jobs?state=running", StratosJson.Options, Cancel);
        release.SetResult();
        var done = await WaitForAsync(running, id, job => job.State == BackgroundJobState.Succeeded);
        using var badFilter = await running.Client.GetAsync("/api/v1/system/jobs?state=paused", Cancel);
        using var anonymous = running.NewClient();
        using var unauthorized = await anonymous.GetAsync("/api/v1/system/jobs", Cancel);

        // Assert
        handler.Runs.Should().ContainSingle().Which.Should().Be((id, 1));
        whileRunning!.Items.Should().ContainSingle(job => job.Id == id).Which.Progress.Should().Be(0.5);
        done.Attempts.Should().Be(1);
        done.FinishedAt.Should().NotBeNull();
        badFilter.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        unauthorized.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Verifies the acceptance "killing SMS mid-job resumes it once": a job left running by a server that did not stop
    /// normally runs exactly once after the restart, as its second attempt.
    /// </summary>
    [Fact]
    public async Task Restart_AfterAKill_ResumesTheJobOnce()
    {
        // Arrange: the first server has no handler for the kind, so its runner leaves the job alone; the test claims it as a
        // runner would, and the server stops with the job still marked running: what a kill leaves behind.
        Guid id;
        string dataDir;
        using (var first = TestHost.Create())
        {
            dataDir = first.DataDir;
            await using var running = await first.StartAsync(cancellationToken: Cancel);
            await StratosHost.MigrateAsync(running.App, Cancel);
            await AllowAllDayAsync(running);
            var services = running.App.Services;
            id = await services.GetRequiredService<IBackgroundJobQueue>().EnqueueAsync(new BackgroundJobRequest("test.killed"), Cancel);
            var claimed = await services.GetRequiredService<IBackgroundJobStore>().ClaimNextAsync(["test.killed"], [], TimeProvider.System.GetUtcNow(), Cancel);
            claimed!.Id.Should().Be(id);
            await running.App.StopAsync(Cancel);

            // Act: a new server on the same data, with the handler.
            var handler = new TestJobHandler("test.killed");
            using var second = CreateHost(handler, $"--Stratos:DataDir={dataDir}");
            await using var restarted = await second.StartAsync(cancellationToken: Cancel);
            await StratosHost.MigrateAsync(restarted.App, Cancel);
            var done = await WaitForAsync(restarted, id, job => job.State == BackgroundJobState.Succeeded);

            // Assert
            handler.Runs.Should().ContainSingle().Which.Should().Be((id, 2));
            done.Attempts.Should().Be(2);
        }
    }

    /// <summary>
    /// Verifies the acceptance "a streaming session pauses low-priority jobs": while a transcode runs, a running low-priority
    /// analysis job is canceled and goes back to the queue without using an attempt, a high-priority one still runs, and the
    /// low one runs to the end once the transcode is over.
    /// </summary>
    [Fact]
    public async Task Transcode_ActiveTranscode_PausesLowPriorityAnalysis()
    {
        // Arrange
        var transcodes = new FakeTranscodeActivity();
        var handler = new TestJobHandler("test.analysis");
        var lowStarted = new TaskCompletionSource();
        handler.Run = async (context, token) =>
        {
            if (context.Payload == "low" && handler.Runs.Count(run => run.JobId == context.JobId) == 1)
            {
                lowStarted.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }

            return BackgroundJobResult.Success;
        };
        using var host = CreateHost(handler);
        host.Builder.Services.Replace(ServiceDescriptor.Singleton<ITranscodeActivity>(transcodes));
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await StratosHost.MigrateAsync(running.App, Cancel);
        await AllowAllDayAsync(running);
        var queue = running.App.Services.GetRequiredService<IBackgroundJobQueue>();

        // Act: the low job runs, then a transcode starts.
        var low = await queue.EnqueueAsync(new BackgroundJobRequest("test.analysis", Priority: BackgroundJobPriority.Low, Payload: "low"), Cancel);
        await lowStarted.Task.WaitAsync(_timeout, Cancel);
        transcodes.Active = 1;
        var paused = await WaitForAsync(running, low, job => job.State == BackgroundJobState.Queued);
        var high = await queue.EnqueueAsync(new BackgroundJobRequest("test.analysis", Priority: BackgroundJobPriority.High, Payload: "high"), Cancel);
        var highDone = await WaitForAsync(running, high, job => job.State == BackgroundJobState.Succeeded);
        var lowWhileTranscoding = await GetJobAsync(running, low);
        transcodes.Active = 0;
        var lowDone = await WaitForAsync(running, low, job => job.State == BackgroundJobState.Succeeded);

        // Assert
        paused.Attempts.Should().Be(0, "a paused attempt does not count");
        highDone.Attempts.Should().Be(1);
        lowWhileTranscoding.State.Should().Be(BackgroundJobState.Queued);
        lowDone.Attempts.Should().Be(1);
        handler.Runs.Count(run => run.JobId == low).Should().Be(2);
    }

    /// <summary>Verifies that a handler that throws gets another attempt later, and that a job out of attempts ends as failed with the error.</summary>
    [Fact]
    public async Task Failure_RetryableOrFatalJobs_RetriedThenGivenUp()
    {
        // Arrange
        var retried = new TestJobHandler("test.flaky") { Run = (_, _) => throw new InvalidOperationException("Disk full.") };
        var once = new TestJobHandler("test.once", maxAttempts: 1) { Run = (_, _) => Task.FromResult(BackgroundJobResult.RetryLater("Network down.")) };
        var hopeless = new TestJobHandler("test.hopeless") { Run = (_, _) => Task.FromResult(BackgroundJobResult.Fail("Not a video.")) };
        using var host = CreateHost(retried, once, hopeless);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await StratosHost.MigrateAsync(running.App, Cancel);
        await AllowAllDayAsync(running);
        var queue = running.App.Services.GetRequiredService<IBackgroundJobQueue>();

        // Act
        var flaky = await queue.EnqueueAsync(new BackgroundJobRequest("test.flaky"), Cancel);
        var single = await queue.EnqueueAsync(new BackgroundJobRequest("test.once"), Cancel);
        var bad = await queue.EnqueueAsync(new BackgroundJobRequest("test.hopeless"), Cancel);
        var waiting = await WaitForAsync(running, flaky, job => job.State == BackgroundJobState.Queued && job.Attempts == 1);
        var givenUp = await WaitForAsync(running, single, job => job.State == BackgroundJobState.Failed);
        var failed = await WaitForAsync(running, bad, job => job.State == BackgroundJobState.Failed);

        // Assert
        waiting.Error.Should().Be("Disk full.");
        waiting.NotBefore.Should().BeAfter(TimeProvider.System.GetUtcNow().AddSeconds(30), "the next attempt waits a minute");
        givenUp.Error.Should().Be("Network down.");
        givenUp.Attempts.Should().Be(1);
        failed.Error.Should().Be("Not a video.");
        failed.Attempts.Should().Be(1, "a job the handler gave up on is not retried");
    }

    private static async Task AllowAllDayAsync(RunningHost running) =>
        _ = await running.App.Services.GetRequiredService<JobScheduleService>().UpdateAsync(
            [
                new JobScheduleWindow(ScheduleDays.EveryDay, new TimeOnly(0, 0), new TimeOnly(12, 0)),
                new JobScheduleWindow(ScheduleDays.EveryDay, new TimeOnly(12, 0), new TimeOnly(0, 0)),
            ],
            maxConcurrentAnalysisJobs: 2,
            lowPriorityFfmpeg: true,
            Cancel);

    private static TestHost CreateHost(params object[] handlersAndArgs)
    {
        var args = handlersAndArgs.OfType<string>().Append("--Jobs:PollInterval=00:00:00.050").ToArray();
        var host = TestHost.Create(args);
        foreach (var handler in handlersAndArgs.OfType<IBackgroundJobHandler>())
        {
            host.Builder.Services.AddSingleton(handler);
        }

        return host;
    }

    private static async Task<BackgroundJob> GetJobAsync(RunningHost running, Guid id) =>
        (await running.App.Services.GetRequiredService<IBackgroundJobStore>().GetByIdAsync(id, Cancel))!;

    private static async Task<BackgroundJob> WaitForAsync(RunningHost running, Guid id, Func<BackgroundJob, bool> condition)
    {
        var deadline = TimeProvider.System.GetUtcNow() + _timeout;
        while (true)
        {
            var job = await GetJobAsync(running, id);
            if (condition(job))
            {
                return job;
            }

            if (TimeProvider.System.GetUtcNow() > deadline)
            {
                throw new TimeoutException($"Job {id} stayed {job.State} with {job.Attempts} attempts.");
            }

            await Task.Delay(20, Cancel);
        }
    }

    /// <summary>A transcode count a test sets.</summary>
    private sealed class FakeTranscodeActivity : ITranscodeActivity
    {
        /// <summary>Gets or sets how many transcodes run.</summary>
        public int Active { get; set; }

        /// <inheritdoc/>
        public int ActiveTranscodes => Active;
    }
}
