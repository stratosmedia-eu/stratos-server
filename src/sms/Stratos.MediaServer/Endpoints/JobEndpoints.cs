// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Stratos.Core.Database;
using Stratos.Core.Jobs;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Jobs;
using Stratos.Sdk.Paging;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps <c>/api/v1/system/jobs</c> and its schedule/override endpoints (TRK-01, TRK-05), for server admins on the home network (D-37).</summary>
internal static class JobEndpoints
{
    /// <summary>Maps the job endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapJobEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/system/jobs", ListAsync)
            .WithTags("System")
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .WithSummary("List background jobs")
            .WithDescription("Running jobs first, then queued ones, then the finished ones of the last days, newest first; a running job carries its progress, and pause reports why background analysis is currently held back. state filters (queued, running, succeeded, failed). Paged (page, pageSize up to 100). Changes arrive live as JobProgress over SignalR.")
            .Produces<BackgroundJobListDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        api.MapGet("/system/jobs/schedule", GetScheduleAsync)
            .WithTags("System")
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .WithSummary("Get background analysis schedule")
            .WithDescription("Returns the configured local-time windows, concurrency limit, FFmpeg priority setting, any active temporary override, and the current pause reason.")
            .Produces<JobScheduleDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        api.MapPut("/system/jobs/schedule", UpdateScheduleAsync)
            .WithTags("System")
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .WithSummary("Update background analysis schedule")
            .WithDescription("Replaces the allowed local-time windows (overlaps are merged; 00:00 to 00:00 is a whole day; an empty list of windows disables background analysis, except high-priority jobs), the concurrent analysis job limit (1 to 16, never above Jobs:MaxConcurrentJobs, which stays the total for all jobs), and the low-priority FFmpeg switch.")
            .Produces<JobScheduleDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        api.MapPost("/system/jobs/run-now", RunNowAsync)
            .WithTags("System")
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .WithSummary("Run background analysis now")
            .WithDescription("Overrides the schedule to run background analysis immediately until the chosen UTC time, or until the analysis queue empties when until is omitted.")
            .Produces<JobScheduleDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        api.MapPost("/system/jobs/pause", PauseAsync)
            .WithTags("System")
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .WithSummary("Pause background analysis")
            .WithDescription("Stops all background analysis, high-priority jobs included, until the chosen future UTC time: running analysis jobs go back into the queue without using an attempt, and the backfill queues nothing. (High-priority jobs run outside the schedule windows, but a pause stops them too.) Other kinds of jobs are not affected.")
            .Produces<JobScheduleDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        return api;
    }

    private static async Task<IResult> ListAsync(
        IBackgroundJobStore store,
        BackgroundJobProgress progress,
        JobScheduleService schedules,
        BackgroundJobKinds kinds,
        BackgroundJobOptions options,
        ITranscodeActivity transcodes,
        TimeProvider time,
        CancellationToken cancellationToken,
        string? state = null,
        int page = PageRequest.FirstPage,
        int pageSize = PageRequest.DefaultPageSize)
    {
        var errors = new Dictionary<string, string[]>();
        var request = new PageRequest(page, pageSize);
        if (!request.IsValid)
        {
            errors["page"] = [$"page is 1 or more and pageSize 1 to {PageRequest.MaxPageSize}."];
        }

        BackgroundJobState? filter = null;
        if (state is not null)
        {
            BackgroundJobState[] matches = [.. Enum.GetValues<BackgroundJobState>().Where(value => EnumText.ToText(value) == state)];
            if (matches.Length == 1)
            {
                filter = matches[0];
            }
            else
            {
                errors["state"] = ["state is queued, running, succeeded, or failed."];
            }
        }

        if (errors.Count > 0)
        {
            return ProblemResult.Validation(errors);
        }

        var (jobs, total) = await store.ListAsync(filter, request, cancellationToken).ConfigureAwait(false);
        var schedule = await schedules.GetAsync(cancellationToken).ConfigureAwait(false);
        var pause = BackgroundJobPolicy.Evaluate(options, schedule, transcodes.ActiveTranscodes, time.GetUtcNow(), time.LocalTimeZone).ToDto();
        var paged = PagedResult.Create<BackgroundJobDto>([.. jobs.Select(job => job.ToDto(progress.Get(job.Id), kinds.IsAnalysis(job.Kind) ? pause : null))], request, total);

        return Results.Ok(new BackgroundJobListDto
        {
            Items = paged.Items,
            Page = paged.Page,
            PageSize = paged.PageSize,
            TotalItems = paged.TotalItems,
            TotalPages = paged.TotalPages,
            Pause = pause,
        });
    }

    private static async Task<IResult> GetScheduleAsync(
        JobScheduleService schedules,
        BackgroundJobOptions options,
        ITranscodeActivity transcodes,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var schedule = await schedules.GetAsync(cancellationToken).ConfigureAwait(false);
        var now = time.GetUtcNow();
        var pause = BackgroundJobPolicy.Evaluate(options, schedule, transcodes.ActiveTranscodes, now, time.LocalTimeZone);
        return Results.Ok(schedule.ToDto(pause, now));
    }

    private static async Task<IResult> UpdateScheduleAsync(
        UpdateJobScheduleRequest request,
        JobScheduleService schedules,
        BackgroundJobOptions options,
        ITranscodeActivity transcodes,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        var parsedWindows = new List<JobScheduleWindow>(request.Windows.Count);

        for (var i = 0; i < request.Windows.Count; i++)
        {
            var window = request.Windows[i];
            if (window is null)
            {
                errors[$"windows[{i}]"] = ["A window cannot be null."];
                continue;
            }

            var days = ScheduleDaysExtensions.FromSdkDays(window.Days);
            if (days == ScheduleDays.None)
            {
                errors[$"windows[{i}].days"] = ["Select at least one day of the week."];
            }

            var startOk = TimeOnly.TryParseExact(window.Start, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start);
            if (!startOk)
            {
                errors[$"windows[{i}].start"] = ["Start must be in HH:mm format (00:00 to 23:59)."];
            }

            var endOk = TimeOnly.TryParseExact(window.End, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end);
            if (!endOk)
            {
                errors[$"windows[{i}].end"] = ["End must be in HH:mm format (00:00 to 23:59)."];
            }

            var wholeDay = startOk && endOk && start == end && start == TimeOnly.MinValue;
            if (startOk && endOk && start == end && !wholeDay)
            {
                errors[$"windows[{i}]"] = ["Start and end times must differ (00:00 to 00:00 means the whole day)."];
            }

            if (days != ScheduleDays.None && startOk && endOk && (start != end || wholeDay))
            {
                parsedWindows.Add(new JobScheduleWindow(days, start, end));
            }
        }

        if (request.MaxConcurrentAnalysisJobs is < JobSchedule.MinConcurrentAnalysisJobs or > JobSchedule.MaxConcurrentAnalysisJobsLimit)
        {
            errors["maxConcurrentAnalysisJobs"] = [$"Must be between {JobSchedule.MinConcurrentAnalysisJobs} and {JobSchedule.MaxConcurrentAnalysisJobsLimit}."];
        }

        if (errors.Count > 0)
        {
            return ProblemResult.Validation(errors);
        }

        var result = await schedules.UpdateAsync(parsedWindows, request.MaxConcurrentAnalysisJobs, request.LowPriorityFfmpeg, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return ProblemResult.From(result.Error);
        }

        var now = time.GetUtcNow();
        var pause = BackgroundJobPolicy.Evaluate(options, result.Value, transcodes.ActiveTranscodes, now, time.LocalTimeZone);
        return Results.Ok(result.Value.ToDto(pause, now));
    }

    private static async Task<IResult> RunNowAsync(
        JobScheduleService schedules,
        BackgroundJobOptions options,
        ITranscodeActivity transcodes,
        TimeProvider time,
        CancellationToken cancellationToken,
        RunNowRequest? request = null)
    {
        var result = await schedules.RunNowAsync(request?.Until, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return ProblemResult.From(result.Error);
        }

        var now = time.GetUtcNow();
        var pause = BackgroundJobPolicy.Evaluate(options, result.Value, transcodes.ActiveTranscodes, now, time.LocalTimeZone);
        return Results.Ok(result.Value.ToDto(pause, now));
    }

    private static async Task<IResult> PauseAsync(
        PauseJobsRequest request,
        JobScheduleService schedules,
        BackgroundJobOptions options,
        ITranscodeActivity transcodes,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var result = await schedules.PauseUntilAsync(request.Until, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return ProblemResult.From(result.Error);
        }

        var now = time.GetUtcNow();
        var pause = BackgroundJobPolicy.Evaluate(options, result.Value, transcodes.ActiveTranscodes, now, time.LocalTimeZone);
        return Results.Ok(result.Value.ToDto(pause, now));
    }
}
