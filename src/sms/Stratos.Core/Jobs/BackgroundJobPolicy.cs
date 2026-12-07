// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Jobs;

/// <summary>The rules that hold analysis back (TRK-01.2, TRK-05): a transcode that runs, a manual pause, and the schedule windows.</summary>
public static class BackgroundJobPolicy
{
    /// <summary>
    /// Tells whether background analysis waits now, and why, using the persisted schedule, temporary overrides, and live
    /// transcode activity (TRK-05).
    /// </summary>
    /// <param name="options">The queue's options (controls <see cref="BackgroundJobOptions.PauseAnalysisWhileTranscoding"/>).</param>
    /// <param name="schedule">The active job schedule and override.</param>
    /// <param name="activeTranscodes">How many transcodes are currently running.</param>
    /// <param name="utcNow">The current UTC instant.</param>
    /// <param name="timeZone">The server's local time zone.</param>
    /// <returns>The pause state, including when the pause ends when known.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="options"/>, <paramref name="schedule"/>, or <paramref name="timeZone"/> is <c>null</c>.
    /// </exception>
    public static AnalysisPauseState Evaluate(
        BackgroundJobOptions options,
        JobSchedule schedule,
        int activeTranscodes,
        DateTimeOffset utcNow,
        TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(timeZone);

        if (options.PauseAnalysisWhileTranscoding && activeTranscodes > 0)
        {
            return new AnalysisPauseState(AnalysisPause.Transcoding);
        }

        if (schedule.Override.Kind == JobScheduleOverrideKind.Pause && schedule.Override.IsActive(utcNow))
        {
            return new AnalysisPauseState(AnalysisPause.PausedUntil, schedule.Override.Until);
        }

        if (schedule.Override.Kind == JobScheduleOverrideKind.RunNow && schedule.Override.IsActive(utcNow))
        {
            return AnalysisPauseState.Active;
        }

        if (schedule.IsAllowed(utcNow, timeZone))
        {
            return AnalysisPauseState.Active;
        }

        return new AnalysisPauseState(AnalysisPause.OutsideSchedule, schedule.GetNextWindowStartUtc(utcNow, timeZone));
    }
}
