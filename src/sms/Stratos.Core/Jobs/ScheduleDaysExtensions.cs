// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Jobs;

namespace Stratos.Core.Jobs;

/// <summary>Helpers for mapping between <see cref="ScheduleDays"/>, <see cref="DayOfWeek"/>, and <see cref="ScheduleDay"/>.</summary>
public static class ScheduleDaysExtensions
{
    private static readonly (ScheduleDays Flag, DayOfWeek Day, ScheduleDay SdkDay)[] AllDays =
    [
        (ScheduleDays.Monday, DayOfWeek.Monday, ScheduleDay.Monday),
        (ScheduleDays.Tuesday, DayOfWeek.Tuesday, ScheduleDay.Tuesday),
        (ScheduleDays.Wednesday, DayOfWeek.Wednesday, ScheduleDay.Wednesday),
        (ScheduleDays.Thursday, DayOfWeek.Thursday, ScheduleDay.Thursday),
        (ScheduleDays.Friday, DayOfWeek.Friday, ScheduleDay.Friday),
        (ScheduleDays.Saturday, DayOfWeek.Saturday, ScheduleDay.Saturday),
        (ScheduleDays.Sunday, DayOfWeek.Sunday, ScheduleDay.Sunday),
    ];

    /// <summary>Converts a <see cref="DayOfWeek"/> to its <see cref="ScheduleDays"/> flag.</summary>
    /// <param name="day">The day of the week.</param>
    /// <returns>The matching single-day flag.</returns>
    public static ScheduleDays FromDayOfWeek(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => ScheduleDays.Monday,
        DayOfWeek.Tuesday => ScheduleDays.Tuesday,
        DayOfWeek.Wednesday => ScheduleDays.Wednesday,
        DayOfWeek.Thursday => ScheduleDays.Thursday,
        DayOfWeek.Friday => ScheduleDays.Friday,
        DayOfWeek.Saturday => ScheduleDays.Saturday,
        DayOfWeek.Sunday => ScheduleDays.Sunday,
        _ => throw new ArgumentOutOfRangeException(nameof(day), day, "Unknown day of week."),
    };

    /// <summary>Returns <c>true</c> when <paramref name="days"/> includes <paramref name="day"/>.</summary>
    /// <param name="days">The day mask.</param>
    /// <param name="day">The day to check.</param>
    /// <returns><c>true</c> if included; otherwise <c>false</c>.</returns>
    public static bool Contains(this ScheduleDays days, DayOfWeek day) => (days & FromDayOfWeek(day)) != 0;

    /// <summary>Converts a <see cref="ScheduleDays"/> mask into an ordered list of SDK <see cref="ScheduleDay"/> values (Monday through Sunday).</summary>
    /// <param name="days">The day mask.</param>
    /// <returns>The ordered list of days.</returns>
    public static IReadOnlyList<ScheduleDay> ToSdkDays(this ScheduleDays days)
    {
        var list = new List<ScheduleDay>(7);
        foreach (var (flag, _, sdkDay) in AllDays)
        {
            if ((days & flag) != 0)
            {
                list.Add(sdkDay);
            }
        }

        return list;
    }

    /// <summary>Converts a collection of SDK <see cref="ScheduleDay"/> values into a <see cref="ScheduleDays"/> mask.</summary>
    /// <param name="days">The SDK days.</param>
    /// <returns>The combined flag mask.</returns>
    public static ScheduleDays FromSdkDays(IEnumerable<ScheduleDay> days)
    {
        ArgumentNullException.ThrowIfNull(days);
        var mask = ScheduleDays.None;
        foreach (var day in days)
        {
            mask |= day switch
            {
                ScheduleDay.Monday => ScheduleDays.Monday,
                ScheduleDay.Tuesday => ScheduleDays.Tuesday,
                ScheduleDay.Wednesday => ScheduleDays.Wednesday,
                ScheduleDay.Thursday => ScheduleDays.Thursday,
                ScheduleDay.Friday => ScheduleDays.Friday,
                ScheduleDay.Saturday => ScheduleDays.Saturday,
                ScheduleDay.Sunday => ScheduleDays.Sunday,
                _ => ScheduleDays.None,
            };
        }

        return mask;
    }

    /// <summary>Converts a 0-based Monday-first index (0 = Monday .. 6 = Sunday) to <see cref="DayOfWeek"/>.</summary>
    /// <param name="mondayFirstIndex">The index in [0, 6].</param>
    /// <returns>The matching <see cref="DayOfWeek"/>.</returns>
    internal static DayOfWeek FromMondayFirstIndex(int mondayFirstIndex) => AllDays[mondayFirstIndex].Day;

    /// <summary>Converts a <see cref="DayOfWeek"/> to a 0-based Monday-first index (0 = Monday .. 6 = Sunday).</summary>
    /// <param name="day">The day of week.</param>
    /// <returns>The index in [0, 6].</returns>
    internal static int ToMondayFirstIndex(DayOfWeek day) => day == DayOfWeek.Sunday ? 6 : (int)day - 1;
}
