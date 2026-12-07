// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Stratos.Core.Results;
using Stratos.Sdk.Jobs;

namespace Stratos.Core.Jobs;

/// <summary>
/// One local-time window during which background analysis may run (TRK-05).
/// The start time is inclusive and the end time is exclusive; when <see cref="End"/> is earlier than <see cref="Start"/>,
/// the window crosses midnight into the following day. <c>00:00</c> to <c>00:00</c> means the whole day.
/// </summary>
/// <param name="Days">The days of the week on which this window starts.</param>
/// <param name="Start">The local start time (inclusive, minute precision).</param>
/// <param name="End">The local end time (exclusive, minute precision).</param>
public sealed record JobScheduleWindow(ScheduleDays Days, TimeOnly Start, TimeOnly End)
{
    /// <summary>Validates and creates a <see cref="JobScheduleWindow"/>.</summary>
    /// <param name="days">The days of the week on which the window starts.</param>
    /// <param name="start">The local start time.</param>
    /// <param name="end">The local end time.</param>
    /// <returns>
    /// The created window, or a validation error if no days are selected or start equals end (except <c>00:00</c> to <c>00:00</c>,
    /// which is the whole day).
    /// </returns>
    public static Result<JobScheduleWindow> Create(ScheduleDays days, TimeOnly start, TimeOnly end)
    {
        var masked = days & ScheduleDays.EveryDay;
        if (masked == ScheduleDays.None)
        {
            return Result.Failure<JobScheduleWindow>(Error.Validation("jobs.schedule.windowDaysEmpty", "A schedule window must apply to at least one day."));
        }

        var normalizedStart = new TimeOnly(start.Hour, start.Minute);
        var normalizedEnd = new TimeOnly(end.Hour, end.Minute);
        if (normalizedStart == normalizedEnd && normalizedStart != TimeOnly.MinValue)
        {
            return Result.Failure<JobScheduleWindow>(Error.Validation("jobs.schedule.windowEmpty", "A schedule window must have different start and end times (00:00 to 00:00 means the whole day)."));
        }

        return Result.Success(new JobScheduleWindow(masked, normalizedStart, normalizedEnd));
    }

    /// <summary>Converts this window to its API DTO.</summary>
    /// <returns>The DTO representation.</returns>
    public JobScheduleWindowDto ToDto() => new()
    {
        Days = Days.ToSdkDays(),
        Start = Start.ToString("HH:mm", CultureInfo.InvariantCulture),
        End = End.ToString("HH:mm", CultureInfo.InvariantCulture),
    };
}
