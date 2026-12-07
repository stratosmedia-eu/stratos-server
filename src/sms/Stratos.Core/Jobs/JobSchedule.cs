// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Sdk.Jobs;

namespace Stratos.Core.Jobs;

/// <summary>
/// The stored schedule, concurrency limit, FFmpeg priority, and temporary override for background analysis jobs (TRK-05).
/// </summary>
/// <remarks>
/// Windows are evaluated in the server's local time zone, may cross midnight (<c>00:00</c> to <c>00:00</c> is the whole day),
/// and have overlapping or adjacent intervals merged on creation. A schedule without windows allows no analysis at all.
/// </remarks>
public sealed class JobSchedule
{
    /// <summary>The minimum allowed number of concurrent background analysis jobs.</summary>
    public const int MinConcurrentAnalysisJobs = 1;

    /// <summary>The maximum allowed number of concurrent background analysis jobs.</summary>
    public const int MaxConcurrentAnalysisJobsLimit = 16;

    /// <summary>The default number of concurrent background analysis jobs.</summary>
    public const int DefaultMaxConcurrentAnalysisJobs = 1;

    private const int MinutesPerDay = 24 * 60;

    private readonly IReadOnlyList<(int StartMinute, int EndMinute)>[] _dayIntervals;

    private JobSchedule(
        IReadOnlyList<JobScheduleWindow> windows,
        IReadOnlyList<(int StartMinute, int EndMinute)>[] dayIntervals,
        int maxConcurrentAnalysisJobs,
        bool lowPriorityFfmpeg,
        JobScheduleOverride activeOverride,
        DateTimeOffset updatedAt)
    {
        Windows = windows;
        _dayIntervals = dayIntervals;
        MaxConcurrentAnalysisJobs = maxConcurrentAnalysisJobs;
        LowPriorityFfmpeg = lowPriorityFfmpeg;
        Override = activeOverride;
        UpdatedAt = updatedAt;
    }

    /// <summary>Gets the normalized allowed local-time windows (overlaps and adjacent windows merged).</summary>
    public IReadOnlyList<JobScheduleWindow> Windows { get; }

    /// <summary>Gets how many background analysis jobs may run concurrently.</summary>
    public int MaxConcurrentAnalysisJobs { get; }

    /// <summary>Gets a value indicating whether background analysis runs FFmpeg at lower OS priority (nice 10 / below normal).</summary>
    public bool LowPriorityFfmpeg { get; }

    /// <summary>Gets the current temporary override (<see cref="JobScheduleOverride.None"/> when inactive).</summary>
    public JobScheduleOverride Override { get; }

    /// <summary>Gets when this schedule was last updated, in UTC.</summary>
    public DateTimeOffset UpdatedAt { get; }

    /// <summary>
    /// Creates the default schedule for a new server (TRK-05): every day 01:00–08:00 plus Monday–Friday 09:00–16:00,
    /// one concurrent analysis job, low-priority FFmpeg enabled.
    /// </summary>
    /// <param name="now">The current UTC timestamp.</param>
    /// <returns>The default schedule.</returns>
    public static JobSchedule Default(DateTimeOffset now)
    {
        JobScheduleWindow[] defaults =
        [
            new(ScheduleDays.EveryDay, new TimeOnly(1, 0), new TimeOnly(8, 0)),
            new(ScheduleDays.Weekdays, new TimeOnly(9, 0), new TimeOnly(16, 0)),
        ];
        return Create(defaults, DefaultMaxConcurrentAnalysisJobs, lowPriorityFfmpeg: true, JobScheduleOverride.None, now).Value;
    }

    /// <summary>
    /// Creates the initial schedule when none is stored yet (TRK-05). The restrictive <see cref="Default"/> is for a new server only:
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>When legacy quiet hours are configured (<see cref="BackgroundJobOptions.QuietHoursStart"/> and
    /// <see cref="BackgroundJobOptions.QuietHoursEnd"/> both set and distinct), they become the equivalent allowed window every day.</item>
    /// <item>Otherwise, an <paramref name="existingServer"/> (one that already has libraries or items) gets an all-day window, so
    /// its analysis runs as before the upgrade.</item>
    /// <item>Otherwise, a new server gets <see cref="Default"/>.</item>
    /// </list>
    /// An upgraded server keeps its old analysis concurrency, <see cref="BackgroundJobOptions.MaxConcurrentJobs"/> (limited to the
    /// allowed range); a new server starts with one.
    /// </remarks>
    /// <param name="options">The legacy queue options.</param>
    /// <param name="existingServer">Whether the server already has libraries or items (it ran before this schedule existed).</param>
    /// <param name="now">The current UTC timestamp.</param>
    /// <returns>The migrated or default schedule.</returns>
    public static JobSchedule FromLegacyOptions(BackgroundJobOptions options, bool existingServer, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(options);
        var oldConcurrency = Math.Clamp(options.MaxConcurrentJobs, MinConcurrentAnalysisJobs, MaxConcurrentAnalysisJobsLimit);
        if (options.QuietHoursStart is { } quietStart && options.QuietHoursEnd is { } quietEnd)
        {
            var start = TimeOnly.FromTimeSpan(NormalizeTimeOfDay(quietStart));
            var end = TimeOnly.FromTimeSpan(NormalizeTimeOfDay(quietEnd));
            if (start != end)
            {
                // Quiet hours [quietStart, quietEnd) mean analysis is allowed during the complement [quietEnd, quietStart).
                JobScheduleWindow[] windows = [new(ScheduleDays.EveryDay, end, start)];
                return Create(windows, existingServer ? oldConcurrency : DefaultMaxConcurrentAnalysisJobs, lowPriorityFfmpeg: true, JobScheduleOverride.None, now).Value;
            }
        }

        if (existingServer)
        {
            JobScheduleWindow[] allDay = [new(ScheduleDays.EveryDay, TimeOnly.MinValue, TimeOnly.MinValue)];
            return Create(allDay, oldConcurrency, lowPriorityFfmpeg: true, JobScheduleOverride.None, now).Value;
        }

        return Default(now);
    }

    /// <summary>Validates and builds a normalized <see cref="JobSchedule"/> with overlapping and adjacent windows merged.</summary>
    /// <param name="windows">The allowed local-time windows (may be empty).</param>
    /// <param name="maxConcurrentAnalysisJobs">How many background analysis jobs may run concurrently (1 to 16).</param>
    /// <param name="lowPriorityFfmpeg">Whether background analysis runs FFmpeg at lower OS priority.</param>
    /// <param name="activeOverride">The active override, or <c>null</c> for <see cref="JobScheduleOverride.None"/>.</param>
    /// <param name="updatedAt">The UTC timestamp of this schedule version.</param>
    /// <returns>The normalized schedule, or a validation error.</returns>
    public static Result<JobSchedule> Create(
        IReadOnlyList<JobScheduleWindow> windows,
        int maxConcurrentAnalysisJobs,
        bool lowPriorityFfmpeg,
        JobScheduleOverride? activeOverride,
        DateTimeOffset updatedAt)
    {
        ArgumentNullException.ThrowIfNull(windows);

        if (maxConcurrentAnalysisJobs is < MinConcurrentAnalysisJobs or > MaxConcurrentAnalysisJobsLimit)
        {
            return Result.Failure<JobSchedule>(Error.Validation(
                "jobs.schedule.concurrencyOutOfRange",
                $"MaxConcurrentAnalysisJobs must be between {MinConcurrentAnalysisJobs} and {MaxConcurrentAnalysisJobsLimit}."));
        }

        var validated = new List<JobScheduleWindow>(windows.Count);
        foreach (var window in windows)
        {
            if (window is null)
            {
                return Result.Failure<JobSchedule>(Error.Validation("jobs.schedule.windowNull", "Schedule windows cannot be null."));
            }

            var created = JobScheduleWindow.Create(window.Days, window.Start, window.End);
            if (created.IsFailure)
            {
                return Result.Failure<JobSchedule>(created.Error);
            }

            validated.Add(created.Value);
        }

        var effectiveOverride = activeOverride ?? JobScheduleOverride.None;
        if (effectiveOverride.Kind == JobScheduleOverrideKind.Pause && effectiveOverride.Until is null)
        {
            return Result.Failure<JobSchedule>(Error.Validation("jobs.schedule.pauseNeedsUntil", "A pause override requires an 'until' timestamp."));
        }

        var dayIntervals = BuildMergedDayIntervals(validated);
        var normalizedWindows = ReconstructWindows(dayIntervals);
        return Result.Success(new JobSchedule(normalizedWindows, dayIntervals, maxConcurrentAnalysisJobs, lowPriorityFfmpeg, effectiveOverride, updatedAt));
    }

    /// <summary>Returns a copy of this schedule with a new temporary override and update timestamp.</summary>
    /// <param name="newOverride">The new override (or <see cref="JobScheduleOverride.None"/> to clear).</param>
    /// <param name="updatedAt">The UTC timestamp of the change.</param>
    /// <returns>The updated schedule.</returns>
    public JobSchedule WithOverride(JobScheduleOverride newOverride, DateTimeOffset updatedAt)
    {
        ArgumentNullException.ThrowIfNull(newOverride);
        return new JobSchedule(Windows, _dayIntervals, MaxConcurrentAnalysisJobs, LowPriorityFfmpeg, newOverride, updatedAt);
    }

    /// <summary>Tells whether background analysis is allowed by the scheduled windows at <paramref name="utcNow"/>.</summary>
    /// <param name="utcNow">The current UTC instant.</param>
    /// <param name="timeZone">The server's local time zone.</param>
    /// <returns><c>true</c> when inside at least one window; otherwise <c>false</c>.</returns>
    public bool IsAllowed(DateTimeOffset utcNow, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);
        var local = TimeZoneInfo.ConvertTime(utcNow, timeZone);
        var dayIndex = ScheduleDaysExtensions.ToMondayFirstIndex(local.DayOfWeek);
        var minuteOfDay = (local.Hour * 60) + local.Minute;
        foreach (var (start, end) in _dayIntervals[dayIndex])
        {
            if (minuteOfDay >= start && minuteOfDay < end)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Finds the UTC start of the next scheduled analysis window strictly after <paramref name="utcNow"/>,
    /// handling daylight saving time transitions (spring-forward gaps and fall-back repeated hours).
    /// </summary>
    /// <param name="utcNow">The current UTC instant.</param>
    /// <param name="timeZone">The server's local time zone.</param>
    /// <returns>The next window start in UTC, or <c>null</c> when no windows are configured.</returns>
    public DateTimeOffset? GetNextWindowStartUtc(DateTimeOffset utcNow, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);
        if (Windows.Count == 0)
        {
            return null;
        }

        var localNow = TimeZoneInfo.ConvertTime(utcNow, timeZone);
        var today = DateOnly.FromDateTime(localNow.DateTime);

        // Scan up to 8 calendar days to cover a full week plus any DST shift.
        for (var dayOffset = 0; dayOffset <= 8; dayOffset++)
        {
            var date = today.AddDays(dayOffset);
            var dayIndex = ScheduleDaysExtensions.ToMondayFirstIndex(date.DayOfWeek);
            foreach (var (startMinute, endMinute) in _dayIntervals[dayIndex])
            {
                if (TryResolveStartUtc(date, startMinute, endMinute, utcNow, timeZone) is { } candidate)
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    /// <summary>Converts this schedule to its API DTO.</summary>
    /// <param name="pause">The current evaluated pause status.</param>
    /// <param name="utcNow">The current UTC instant.</param>
    /// <returns>The DTO representation.</returns>
    public JobScheduleDto ToDto(AnalysisPauseState pause, DateTimeOffset utcNow) => new()
    {
        Windows = [.. Windows.Select(window => window.ToDto())],
        MaxConcurrentAnalysisJobs = MaxConcurrentAnalysisJobs,
        LowPriorityFfmpeg = LowPriorityFfmpeg,
        Override = Override.ToDto(utcNow),
        Pause = pause.ToDto(),
        UpdatedAt = UpdatedAt,
    };

    private static DateTimeOffset? TryResolveStartUtc(
        DateOnly date,
        int startMinute,
        int endMinute,
        DateTimeOffset utcNow,
        TimeZoneInfo timeZone)
    {
        var startLocal = date.ToDateTime(MinuteToTimeOnly(startMinute), DateTimeKind.Unspecified);

        // Spring-forward gap: advance to the first valid local minute still inside [startMinute, endMinute).
        if (timeZone.IsInvalidTime(startLocal))
        {
            for (var minute = startMinute + 1; minute < endMinute; minute++)
            {
                var probe = date.ToDateTime(MinuteToTimeOnly(minute), DateTimeKind.Unspecified);
                if (!timeZone.IsInvalidTime(probe))
                {
                    var utc = new DateTimeOffset(probe, timeZone.GetUtcOffset(probe)).ToUniversalTime();
                    return utc > utcNow ? utc : null;
                }
            }

            return null;
        }

        // Fall-back repeated hour: check the earlier UTC occurrence (larger offset) first, then the later one.
        if (timeZone.IsAmbiguousTime(startLocal))
        {
            var offsets = timeZone.GetAmbiguousTimeOffsets(startLocal);
            Array.Sort(offsets, static (a, b) => b.CompareTo(a));
            foreach (var offset in offsets)
            {
                var utc = new DateTimeOffset(startLocal, offset).ToUniversalTime();
                if (utc > utcNow)
                {
                    return utc;
                }
            }

            return null;
        }

        var candidate = new DateTimeOffset(startLocal, timeZone.GetUtcOffset(startLocal)).ToUniversalTime();
        return candidate > utcNow ? candidate : null;
    }

    private static IReadOnlyList<(int StartMinute, int EndMinute)>[] BuildMergedDayIntervals(IReadOnlyList<JobScheduleWindow> windows)
    {
        var raw = new List<(int Start, int End)>[7];
        for (var i = 0; i < 7; i++)
        {
            raw[i] = [];
        }

        foreach (var window in windows)
        {
            var startMin = (window.Start.Hour * 60) + window.Start.Minute;
            var endMin = (window.End.Hour * 60) + window.End.Minute;

            for (var dayIndex = 0; dayIndex < 7; dayIndex++)
            {
                var day = ScheduleDaysExtensions.FromMondayFirstIndex(dayIndex);
                if (!window.Days.Contains(day))
                {
                    continue;
                }

                if (startMin < endMin)
                {
                    raw[dayIndex].Add((startMin, endMin));
                }
                else
                {
                    // Crosses midnight (or ends at 00:00): [startMin, 1440) on this day, and [0, endMin) on the next day if endMin > 0.
                    raw[dayIndex].Add((startMin, MinutesPerDay));
                    if (endMin > 0)
                    {
                        var nextDayIndex = (dayIndex + 1) % 7;
                        raw[nextDayIndex].Add((0, endMin));
                    }
                }
            }
        }

        var merged = new IReadOnlyList<(int StartMinute, int EndMinute)>[7];
        for (var i = 0; i < 7; i++)
        {
            merged[i] = MergeIntervals(raw[i]);
        }

        return merged;
    }

    private static List<(int StartMinute, int EndMinute)> MergeIntervals(List<(int Start, int End)> intervals)
    {
        if (intervals.Count == 0)
        {
            return [];
        }

        intervals.Sort(static (a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.End.CompareTo(b.End));
        var result = new List<(int StartMinute, int EndMinute)>(intervals.Count) { intervals[0] };
        for (var i = 1; i < intervals.Count; i++)
        {
            var current = result[^1];
            var next = intervals[i];
            if (next.Start <= current.EndMinute)
            {
                result[^1] = (current.StartMinute, Math.Max(current.EndMinute, next.End));
            }
            else
            {
                result.Add(next);
            }
        }

        return result;
    }

    private static IReadOnlyList<JobScheduleWindow> ReconstructWindows(IReadOnlyList<(int StartMinute, int EndMinute)>[] dayIntervals)
    {
        var consumed = new HashSet<(int Day, int Index)>();
        var grouped = new Dictionary<(TimeOnly Start, TimeOnly End), ScheduleDays>();

        void Add(int dayIndex, TimeOnly start, TimeOnly end)
        {
            var flag = ScheduleDaysExtensions.FromDayOfWeek(ScheduleDaysExtensions.FromMondayFirstIndex(dayIndex));
            grouped[(start, end)] = grouped.GetValueOrDefault((start, end)) | flag;
        }

        // First, stitch midnight-crossing pairs: day d ends at 1440 with start > nextEnd, and next day starts at 0 with end < 1440.
        for (var d = 0; d < 7; d++)
        {
            var list = dayIntervals[d];
            if (list.Count == 0)
            {
                continue;
            }

            var lastIdx = list.Count - 1;
            var (tailStart, tailEnd) = list[lastIdx];
            if (tailStart <= 0 || tailEnd != MinutesPerDay)
            {
                continue;
            }

            var nextDay = (d + 1) % 7;
            var nextList = dayIntervals[nextDay];
            if (nextList.Count == 0 || consumed.Contains((nextDay, 0)))
            {
                continue;
            }

            var (headStart, headEnd) = nextList[0];
            if (headStart == 0 && headEnd < MinutesPerDay && tailStart > headEnd)
            {
                consumed.Add((d, lastIdx));
                consumed.Add((nextDay, 0));
                Add(d, MinuteToTimeOnly(tailStart), MinuteToTimeOnly(headEnd));
            }
        }

        // Emit remaining per-day intervals.
        for (var d = 0; d < 7; d++)
        {
            var list = dayIntervals[d];
            for (var i = 0; i < list.Count; i++)
            {
                if (consumed.Contains((d, i)))
                {
                    continue;
                }

                var (start, end) = list[i];
                // An interval that runs to the end of the day ends at 00:00; a whole day is 00:00 to 00:00.
                Add(d, MinuteToTimeOnly(start), end == MinutesPerDay ? TimeOnly.MinValue : MinuteToTimeOnly(end));
            }
        }

        return [.. grouped
            .OrderBy(entry => entry.Key.Start)
            .ThenBy(entry => entry.Key.End)
            .Select(entry => new JobScheduleWindow(entry.Value, entry.Key.Start, entry.Key.End))];
    }

    private static TimeOnly MinuteToTimeOnly(int minute) => new(minute / 60, minute % 60);

    private static TimeSpan NormalizeTimeOfDay(TimeSpan time)
    {
        var totalMinutes = (int)Math.Floor(time.TotalMinutes) % MinutesPerDay;
        if (totalMinutes < 0)
        {
            totalMinutes += MinutesPerDay;
        }

        return TimeSpan.FromMinutes(totalMinutes);
    }
}
