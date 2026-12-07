// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Stratos.Core.Results;
using Stratos.Core.Jobs;

namespace Stratos.Core.Tests.Jobs;

/// <summary>Tests the background analysis schedule domain model, overlap merging, DST handling, and policy evaluation (TRK-05).</summary>
public sealed class JobScheduleTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that the default schedule matches TRK-05: daily 01:00–08:00 plus weekdays 09:00–16:00, concurrency 1, low-priority FFmpeg on.</summary>
    [Fact]
    public void Default_NewServer_HasExpectedWindowsAndSettings()
    {
        // Act
        var schedule = JobSchedule.Default(Now);

        // Assert
        schedule.MaxConcurrentAnalysisJobs.Should().Be(1);
        schedule.LowPriorityFfmpeg.Should().BeTrue();
        schedule.Override.Should().Be(JobScheduleOverride.None);
        schedule.Windows.Should().BeEquivalentTo(
        [
            new JobScheduleWindow(ScheduleDays.EveryDay, new TimeOnly(1, 0), new TimeOnly(8, 0)),
            new JobScheduleWindow(ScheduleDays.Weekdays, new TimeOnly(9, 0), new TimeOnly(16, 0)),
        ]);
    }

    /// <summary>Verifies that legacy quiet hours convert into the complementary daily allowed window, and unset quiet hours fall back to defaults.</summary>
    [Fact]
    public void FromLegacyOptions_QuietHours_ConvertsToEquivalentAllowedWindow()
    {
        // Arrange
        var eveningQuiet = new BackgroundJobOptions { QuietHoursStart = TimeSpan.FromHours(18), QuietHoursEnd = TimeSpan.FromHours(23) };
        var overnightQuiet = new BackgroundJobOptions { QuietHoursStart = TimeSpan.FromHours(22), QuietHoursEnd = TimeSpan.FromHours(6) };
        var noQuiet = new BackgroundJobOptions();

        // Act
        var fromEvening = JobSchedule.FromLegacyOptions(eveningQuiet, existingServer: false, Now);
        var fromOvernight = JobSchedule.FromLegacyOptions(overnightQuiet, existingServer: false, Now);
        var fromNone = JobSchedule.FromLegacyOptions(noQuiet, existingServer: false, Now);

        // Assert
        fromEvening.Windows.Should().ContainSingle().Which.Should().Be(new JobScheduleWindow(ScheduleDays.EveryDay, new TimeOnly(23, 0), new TimeOnly(18, 0)));
        fromOvernight.Windows.Should().ContainSingle().Which.Should().Be(new JobScheduleWindow(ScheduleDays.EveryDay, new TimeOnly(6, 0), new TimeOnly(22, 0)));
        fromNone.Windows.Should().BeEquivalentTo(JobSchedule.Default(Now).Windows);
    }

    /// <summary>
    /// Verifies H1: an existing server (libraries or items) without legacy quiet hours gets an all-day schedule with the old
    /// concurrency (<c>Jobs:MaxConcurrentJobs</c>), while a legacy quiet-hours window keeps that old concurrency too.
    /// </summary>
    [Fact]
    public void FromLegacyOptions_ExistingServerWithoutQuietHours_AllowsAllDayWithOldConcurrency()
    {
        // Arrange
        var noQuiet = new BackgroundJobOptions();
        var quiet = new BackgroundJobOptions { QuietHoursStart = TimeSpan.FromHours(18), QuietHoursEnd = TimeSpan.FromHours(23) };

        // Act
        var upgraded = JobSchedule.FromLegacyOptions(noQuiet, existingServer: true, Now);
        var upgradedQuiet = JobSchedule.FromLegacyOptions(quiet, existingServer: true, Now);

        // Assert
        upgraded.Windows.Should().ContainSingle().Which.Should().Be(new JobScheduleWindow(ScheduleDays.EveryDay, TimeOnly.MinValue, TimeOnly.MinValue));
        upgraded.MaxConcurrentAnalysisJobs.Should().Be(2);
        upgraded.LowPriorityFfmpeg.Should().BeTrue();
        foreach (var hour in new[] { 0, 3, 12, 20, 23 })
        {
            upgraded.IsAllowed(new DateTimeOffset(2026, 11, 19, hour, 30, 0, TimeSpan.Zero), TimeZoneInfo.Utc).Should().BeTrue();
        }

        upgradedQuiet.Windows.Should().ContainSingle().Which.Should().Be(new JobScheduleWindow(ScheduleDays.EveryDay, new TimeOnly(23, 0), new TimeOnly(18, 0)));
        upgradedQuiet.MaxConcurrentAnalysisJobs.Should().Be(2);
    }

    /// <summary>Verifies L7: 00:00 to 00:00 is accepted as the whole day, comes back as one window, and any other equal start and end is still refused.</summary>
    [Fact]
    public void Create_MidnightToMidnight_IsOneWholeDayWindow()
    {
        // Act
        var wholeDay = JobSchedule.Create([new JobScheduleWindow(ScheduleDays.EveryDay, TimeOnly.MinValue, TimeOnly.MinValue)], 1, true, JobScheduleOverride.None, Now);
        var split = JobSchedule.Create(
            [
                new JobScheduleWindow(ScheduleDays.EveryDay, new TimeOnly(0, 0), new TimeOnly(12, 0)),
                new JobScheduleWindow(ScheduleDays.EveryDay, new TimeOnly(12, 0), new TimeOnly(0, 0)),
            ],
            1,
            true,
            JobScheduleOverride.None,
            Now);

        // Assert
        wholeDay.IsSuccess.Should().BeTrue();
        wholeDay.Value.Windows.Should().ContainSingle().Which.Should().Be(new JobScheduleWindow(ScheduleDays.EveryDay, TimeOnly.MinValue, TimeOnly.MinValue));
        split.Value.Windows.Should().BeEquivalentTo(wholeDay.Value.Windows);
        wholeDay.Value.IsAllowed(new DateTimeOffset(2026, 11, 22, 23, 59, 0, TimeSpan.Zero), TimeZoneInfo.Utc).Should().BeTrue();
        JobScheduleWindow.Create(ScheduleDays.Monday, new TimeOnly(5, 0), new TimeOnly(5, 0)).IsFailure.Should().BeTrue();
    }

    /// <summary>Verifies that overlapping and adjacent windows are merged cleanly, including across midnight.</summary>
    [Fact]
    public void Create_OverlappingAndAdjacentWindows_MergesThem()
    {
        // Arrange: daily 04:00–06:00 + weekdays 05:00–08:00 + weekdays 08:00–09:00
        JobScheduleWindow[] windows =
        [
            new(ScheduleDays.EveryDay, new TimeOnly(4, 0), new TimeOnly(6, 0)),
            new(ScheduleDays.Weekdays, new TimeOnly(5, 0), new TimeOnly(8, 0)),
            new(ScheduleDays.Weekdays, new TimeOnly(8, 0), new TimeOnly(9, 0)),
        ];

        // Act
        var result = JobSchedule.Create(windows, 2, lowPriorityFfmpeg: true, JobScheduleOverride.None, Now);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Windows.Should().BeEquivalentTo(
        [
            new JobScheduleWindow(ScheduleDays.Weekends, new TimeOnly(4, 0), new TimeOnly(6, 0)),
            new JobScheduleWindow(ScheduleDays.Weekdays, new TimeOnly(4, 0), new TimeOnly(9, 0)),
        ]);

        // Cross-midnight overlap: Friday 22:00–04:00 + Saturday 02:00–06:00 => Friday 22:00–06:00
        JobScheduleWindow[] crossMidnight =
        [
            new(ScheduleDays.Friday, new TimeOnly(22, 0), new TimeOnly(4, 0)),
            new(ScheduleDays.Saturday, new TimeOnly(2, 0), new TimeOnly(6, 0)),
        ];
        var mergedMidnight = JobSchedule.Create(crossMidnight, 1, lowPriorityFfmpeg: true, JobScheduleOverride.None, Now);
        mergedMidnight.IsSuccess.Should().BeTrue();
        mergedMidnight.Value.Windows.Should().ContainSingle().Which.Should().Be(new JobScheduleWindow(ScheduleDays.Friday, new TimeOnly(22, 0), new TimeOnly(6, 0)));
    }

    /// <summary>Verifies validation errors for invalid concurrency, empty days, equal start/end, and pause without deadline.</summary>
    [Fact]
    public void Create_InvalidInputs_ReturnsValidationFailure()
    {
        // Act + Assert
        JobSchedule.Create([], 0, true, JobScheduleOverride.None, Now).IsFailure.Should().BeTrue();
        JobSchedule.Create([], 17, true, JobScheduleOverride.None, Now).IsFailure.Should().BeTrue();
        JobSchedule.Create([new JobScheduleWindow(ScheduleDays.None, new TimeOnly(1, 0), new TimeOnly(2, 0))], 1, true, JobScheduleOverride.None, Now).IsFailure.Should().BeTrue();
        JobSchedule.Create([new JobScheduleWindow(ScheduleDays.Monday, new TimeOnly(4, 0), new TimeOnly(4, 0))], 1, true, JobScheduleOverride.None, Now).IsFailure.Should().BeTrue();
        JobSchedule.Create([], 1, true, new JobScheduleOverride(JobScheduleOverrideKind.Pause, null), Now).IsFailure.Should().BeTrue();
    }

    /// <summary>
    /// Verifies TRK-05 acceptance: with 04:00–06:00 daily and 12:00–20:00 Mon–Fri, analysis is allowed only inside those
    /// windows on a fake clock, and outside them returns OutsideSchedule with the next window start.
    /// </summary>
    [Fact]
    public void Evaluate_AcceptanceWindows_AllowsOnlyInsideWindows()
    {
        // Arrange
        var schedule = JobSchedule.Create(
            [
                new JobScheduleWindow(ScheduleDays.EveryDay, new TimeOnly(4, 0), new TimeOnly(6, 0)),
                new JobScheduleWindow(ScheduleDays.Weekdays, new TimeOnly(12, 0), new TimeOnly(20, 0)),
            ],
            1,
            true,
            JobScheduleOverride.None,
            Now).Value;
        var options = new BackgroundJobOptions();
        var utc = TimeZoneInfo.Utc;

        // Thursday 2026-11-19
        var thu0400 = new DateTimeOffset(2026, 11, 19, 4, 0, 0, TimeSpan.Zero);
        var thu0600 = new DateTimeOffset(2026, 11, 19, 6, 0, 0, TimeSpan.Zero);
        var thu1500 = new DateTimeOffset(2026, 11, 19, 15, 0, 0, TimeSpan.Zero);
        var thu2100 = new DateTimeOffset(2026, 11, 19, 21, 0, 0, TimeSpan.Zero);

        // Saturday 2026-11-21
        var sat0500 = new DateTimeOffset(2026, 11, 21, 5, 0, 0, TimeSpan.Zero);
        var sat1500 = new DateTimeOffset(2026, 11, 21, 15, 0, 0, TimeSpan.Zero);

        // Act + Assert
        BackgroundJobPolicy.Evaluate(options, schedule, 0, thu0400, utc).Should().Be(AnalysisPauseState.Active);
        BackgroundJobPolicy.Evaluate(options, schedule, 0, thu0600, utc).Should().Be(new AnalysisPauseState(AnalysisPause.OutsideSchedule, new DateTimeOffset(2026, 11, 19, 12, 0, 0, TimeSpan.Zero)));
        BackgroundJobPolicy.Evaluate(options, schedule, 0, thu1500, utc).Should().Be(AnalysisPauseState.Active);
        BackgroundJobPolicy.Evaluate(options, schedule, 0, thu2100, utc).Should().Be(new AnalysisPauseState(AnalysisPause.OutsideSchedule, new DateTimeOffset(2026, 11, 20, 4, 0, 0, TimeSpan.Zero)));
        BackgroundJobPolicy.Evaluate(options, schedule, 0, sat0500, utc).Should().Be(AnalysisPauseState.Active);
        BackgroundJobPolicy.Evaluate(options, schedule, 0, sat1500, utc).Should().Be(new AnalysisPauseState(AnalysisPause.OutsideSchedule, new DateTimeOffset(2026, 11, 22, 4, 0, 0, TimeSpan.Zero)));
    }

    /// <summary>Verifies that a window crossing midnight applies on the starting day's evening and the following day's morning only.</summary>
    [Fact]
    public void IsAllowed_CrossingMidnight_AppliesToStartEveningAndFollowingMorning()
    {
        // Arrange: Friday 22:00–06:00
        var schedule = JobSchedule.Create(
            [new JobScheduleWindow(ScheduleDays.Friday, new TimeOnly(22, 0), new TimeOnly(6, 0))],
            1,
            true,
            JobScheduleOverride.None,
            Now).Value;
        var utc = TimeZoneInfo.Utc;

        // 2026-11-20 is Friday, 2026-11-21 is Saturday
        schedule.IsAllowed(new DateTimeOffset(2026, 11, 20, 5, 0, 0, TimeSpan.Zero), utc).Should().BeFalse("Thursday did not start a window");
        schedule.IsAllowed(new DateTimeOffset(2026, 11, 20, 21, 59, 0, TimeSpan.Zero), utc).Should().BeFalse();
        schedule.IsAllowed(new DateTimeOffset(2026, 11, 20, 22, 0, 0, TimeSpan.Zero), utc).Should().BeTrue();
        schedule.IsAllowed(new DateTimeOffset(2026, 11, 21, 0, 0, 0, TimeSpan.Zero), utc).Should().BeTrue();
        schedule.IsAllowed(new DateTimeOffset(2026, 11, 21, 5, 59, 0, TimeSpan.Zero), utc).Should().BeTrue();
        schedule.IsAllowed(new DateTimeOffset(2026, 11, 21, 6, 0, 0, TimeSpan.Zero), utc).Should().BeFalse();
    }

    /// <summary>Verifies schedule evaluation and next-window calculation across a spring-forward DST transition (skipped hour).</summary>
    [Fact]
    public void Evaluate_DstSpringForward_HandlesSkippedHourWithoutError()
    {
        // Arrange: Europe/Zagreb springs forward on Sunday 2026-03-29 at 02:00 CET (+01:00) -> 03:00 CEST (+02:00).
        var zagreb = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zagreb");
        var options = new BackgroundJobOptions();

        // Window starting inside the skipped hour (02:30–04:00) should begin at 03:00 CEST (01:00Z).
        var partialGap = JobSchedule.Create(
            [new JobScheduleWindow(ScheduleDays.Sunday, new TimeOnly(2, 30), new TimeOnly(4, 0))],
            1,
            true,
            JobScheduleOverride.None,
            Now).Value;

        // Window entirely inside the skipped hour (02:00–03:00) should skip 2026-03-29 and point to next Sunday 2026-04-05 02:00 CEST (00:00Z).
        var fullGap = JobSchedule.Create(
            [new JobScheduleWindow(ScheduleDays.Sunday, new TimeOnly(2, 0), new TimeOnly(3, 0))],
            1,
            true,
            JobScheduleOverride.None,
            Now).Value;

        var beforeJump = new DateTimeOffset(2026, 3, 29, 0, 30, 0, TimeSpan.Zero); // 01:30 CET
        var rightAfterJump = new DateTimeOffset(2026, 3, 29, 1, 0, 0, TimeSpan.Zero); // 03:00 CEST

        // Act
        var partialBefore = BackgroundJobPolicy.Evaluate(options, partialGap, 0, beforeJump, zagreb);
        var partialAfter = BackgroundJobPolicy.Evaluate(options, partialGap, 0, rightAfterJump, zagreb);
        var fullBefore = BackgroundJobPolicy.Evaluate(options, fullGap, 0, beforeJump, zagreb);

        // Assert
        partialBefore.Should().Be(new AnalysisPauseState(AnalysisPause.OutsideSchedule, new DateTimeOffset(2026, 3, 29, 1, 0, 0, TimeSpan.Zero)));
        partialAfter.Should().Be(AnalysisPauseState.Active);
        fullBefore.Should().Be(new AnalysisPauseState(AnalysisPause.OutsideSchedule, new DateTimeOffset(2026, 4, 5, 0, 0, 0, TimeSpan.Zero)));
    }

    /// <summary>Verifies schedule evaluation and next-window calculation across a fall-back DST transition (repeated hour).</summary>
    [Fact]
    public void Evaluate_DstFallBack_HandlesRepeatedHourCorrectly()
    {
        // Arrange: Europe/Zagreb falls back on Sunday 2026-10-25 at 03:00 CEST (+02:00) -> 02:00 CET (+01:00).
        var zagreb = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zagreb");
        var options = new BackgroundJobOptions();
        var schedule = JobSchedule.Create(
            [new JobScheduleWindow(ScheduleDays.Sunday, new TimeOnly(2, 0), new TimeOnly(3, 0))],
            1,
            true,
            JobScheduleOverride.None,
            Now).Value;

        var beforeWindow = new DateTimeOffset(2026, 10, 24, 23, 30, 0, TimeSpan.Zero); // 01:30 CEST
        var firstPass = new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero); // 02:30 CEST (first)
        var secondPass = new DateTimeOffset(2026, 10, 25, 1, 30, 0, TimeSpan.Zero); // 02:30 CET (second)
        var afterWindow = new DateTimeOffset(2026, 10, 25, 2, 0, 0, TimeSpan.Zero); // 03:00 CET

        // Act + Assert
        BackgroundJobPolicy.Evaluate(options, schedule, 0, beforeWindow, zagreb)
            .Should().Be(new AnalysisPauseState(AnalysisPause.OutsideSchedule, new DateTimeOffset(2026, 10, 25, 0, 0, 0, TimeSpan.Zero)));
        BackgroundJobPolicy.Evaluate(options, schedule, 0, firstPass, zagreb).Should().Be(AnalysisPauseState.Active);
        BackgroundJobPolicy.Evaluate(options, schedule, 0, secondPass, zagreb).Should().Be(AnalysisPauseState.Active);
        BackgroundJobPolicy.Evaluate(options, schedule, 0, afterWindow, zagreb).Reason.Should().Be(AnalysisPause.OutsideSchedule);
    }

    /// <summary>Verifies policy precedence: transcoding beats overrides, pause beats window, run-now beats outside-window, and expired overrides fall back.</summary>
    [Fact]
    public void Evaluate_Precedence_TranscodingThenPauseThenRunNowThenSchedule()
    {
        // Arrange
        var options = new BackgroundJobOptions { PauseAnalysisWhileTranscoding = true };
        var utc = TimeZoneInfo.Utc;
        var insideWindow = new DateTimeOffset(2026, 11, 19, 10, 0, 0, TimeSpan.Zero); // Thu 10:00
        var outsideWindow = new DateTimeOffset(2026, 11, 19, 20, 0, 0, TimeSpan.Zero); // Thu 20:00

        var baseSchedule = JobSchedule.Default(Now);
        var paused = baseSchedule.WithOverride(JobScheduleOverride.PauseUntil(insideWindow.AddHours(2)), Now);
        var expiredPause = baseSchedule.WithOverride(JobScheduleOverride.PauseUntil(insideWindow.AddMinutes(-1)), Now);
        var runNow = baseSchedule.WithOverride(JobScheduleOverride.RunNow(outsideWindow.AddHours(1)), Now);
        var expiredRunNow = baseSchedule.WithOverride(JobScheduleOverride.RunNow(outsideWindow.AddMinutes(-1)), Now);

        // Act + Assert
        BackgroundJobPolicy.Evaluate(options, runNow, 1, outsideWindow, utc).Should().Be(new AnalysisPauseState(AnalysisPause.Transcoding));
        BackgroundJobPolicy.Evaluate(options, paused, 0, insideWindow, utc).Should().Be(new AnalysisPauseState(AnalysisPause.PausedUntil, insideWindow.AddHours(2)));
        BackgroundJobPolicy.Evaluate(options, expiredPause, 0, insideWindow, utc).Should().Be(AnalysisPauseState.Active);
        BackgroundJobPolicy.Evaluate(options, runNow, 0, outsideWindow, utc).Should().Be(AnalysisPauseState.Active);
        BackgroundJobPolicy.Evaluate(options, expiredRunNow, 0, outsideWindow, utc).Reason.Should().Be(AnalysisPause.OutsideSchedule);
    }

    /// <summary>Verifies JobScheduleService migrates legacy options once, caches the row, and rejects past deadlines.</summary>
    [Fact]
    public async Task JobScheduleService_FirstReadAndOverrides_PersistsAndValidates()
    {
        // Arrange
        var store = Substitute.For<IJobScheduleStore>();
        store.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<JobSchedule>(IJobScheduleStore.NotStored));
        var options = new BackgroundJobOptions { QuietHoursStart = TimeSpan.FromHours(19), QuietHoursEnd = TimeSpan.FromHours(23) };
        using var signal = new BackgroundJobSignal();
        var clock = new FixedTimeProvider(Now);
        using var service = new JobScheduleService(store, options, signal, clock, NullLogger<JobScheduleService>.Instance);

        // Act
        var initial = await service.GetAsync(Cancel);
        var cached = await service.GetAsync(Cancel);
        var pastPause = await service.PauseUntilAsync(Now.AddMinutes(-5), Cancel);
        var pastRunNow = await service.RunNowAsync(Now, Cancel);
        var validPause = await service.PauseUntilAsync(Now.AddHours(2), Cancel);

        // Assert
        initial.Windows.Should().ContainSingle().Which.Should().Be(new JobScheduleWindow(ScheduleDays.EveryDay, new TimeOnly(23, 0), new TimeOnly(19, 0)));
        cached.Should().BeSameAs(initial);
        await store.Received(1).GetAsync(Arg.Any<CancellationToken>());
        pastPause.IsFailure.Should().BeTrue();
        pastRunNow.IsFailure.Should().BeTrue();
        validPause.IsSuccess.Should().BeTrue();
        validPause.Value.Override.Should().Be(JobScheduleOverride.PauseUntil(Now.AddHours(2)));
    }

    /// <summary>Verifies H1 through the service: a first read on a server that already has data stores the all-day schedule.</summary>
    [Fact]
    public async Task JobScheduleService_FirstReadOnExistingServer_StoresAllDaySchedule()
    {
        // Arrange
        var store = Substitute.For<IJobScheduleStore>();
        store.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<JobSchedule>(IJobScheduleStore.NotStored));
        store.HasExistingDataAsync(Arg.Any<CancellationToken>()).Returns(true);
        using var signal = new BackgroundJobSignal();
        using var service = new JobScheduleService(store, new BackgroundJobOptions(), signal, new FixedTimeProvider(Now), NullLogger<JobScheduleService>.Instance);

        // Act
        var schedule = await service.GetAsync(Cancel);

        // Assert
        schedule.Windows.Should().ContainSingle().Which.Days.Should().Be(ScheduleDays.EveryDay);
        schedule.MaxConcurrentAnalysisJobs.Should().Be(2);
        await store.Received(1).SaveAsync(schedule, Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies L5: a stored row that cannot be read does not throw; the service falls back to the default schedule and saves it.</summary>
    [Fact]
    public async Task JobScheduleService_UnreadableStoredRow_FallsBackToDefault()
    {
        // Arrange
        var store = Substitute.For<IJobScheduleStore>();
        store.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<JobSchedule>(Error.Unexpected("jobs.schedule.stored.windowsUnreadable", "unreadable")));
        using var signal = new BackgroundJobSignal();
        using var service = new JobScheduleService(store, new BackgroundJobOptions(), signal, new FixedTimeProvider(Now), NullLogger<JobScheduleService>.Instance);

        // Act
        var schedule = await service.GetAsync(Cancel);

        // Assert
        schedule.Windows.Should().BeEquivalentTo(JobSchedule.Default(Now).Windows);
        await store.Received(1).SaveAsync(schedule, Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies M2: clearing is compare-and-clear; an override that was replaced since the caller looked stays.</summary>
    [Fact]
    public async Task ClearOverrideAsync_OverrideReplacedMeanwhile_KeepsTheNewerOverride()
    {
        // Arrange
        var store = Substitute.For<IJobScheduleStore>();
        store.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<JobSchedule>(IJobScheduleStore.NotStored));
        using var signal = new BackgroundJobSignal();
        var clock = new FixedTimeProvider(Now);
        using var service = new JobScheduleService(store, new BackgroundJobOptions(), signal, clock, NullLogger<JobScheduleService>.Instance);
        var runNow = (await service.RunNowAsync(null, Cancel)).Value;

        // Act: an admin pauses after the runner decided to clear the run-now override.
        clock.UtcNow = Now.AddSeconds(1);
        var pause = (await service.PauseUntilAsync(Now.AddHours(1), Cancel)).Value;
        var clearedStale = await service.ClearOverrideAsync(runNow, Cancel);
        var stillPaused = await service.GetAsync(Cancel);
        var clearedCurrent = await service.ClearOverrideAsync(pause, Cancel);
        var afterClear = await service.GetAsync(Cancel);

        // Assert
        clearedStale.Should().BeFalse();
        stillPaused.Override.Should().Be(JobScheduleOverride.PauseUntil(Now.AddHours(1)));
        clearedCurrent.Should().BeTrue();
        afterClear.Override.Should().Be(JobScheduleOverride.None);
    }
}
