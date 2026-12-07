// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Jobs;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>Contract tests for <see cref="IJobScheduleStore"/> across every database provider (TRK-05, D-15).</summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class JobScheduleStoreContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset Now = new(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that an empty database reports "not stored", and saving and updating round-trips windows, concurrency, priority, and overrides.</summary>
    [Fact]
    public async Task SaveAndGet_ScheduleAndOverrides_RoundTripsCleanly()
    {
        // Arrange
        var store = await GetAsync<IJobScheduleStore>();

        // An empty table is "not stored".
        (await store.GetAsync(Cancel)).Error.Code.Should().Be(IJobScheduleStore.NotStored.Code);

        // Save schedule with midnight-crossing window and pause override.
        var initial = JobSchedule.Create(
            [
                new JobScheduleWindow(ScheduleDays.EveryDay, new TimeOnly(22, 0), new TimeOnly(6, 0)),
                new JobScheduleWindow(ScheduleDays.Weekdays, new TimeOnly(12, 0), new TimeOnly(16, 0)),
            ],
            maxConcurrentAnalysisJobs: 3,
            lowPriorityFfmpeg: false,
            activeOverride: JobScheduleOverride.PauseUntil(Now.AddHours(4)),
            updatedAt: Now).Value;

        // Act
        await store.SaveAsync(initial, Cancel);
        var loaded = (await store.GetAsync(Cancel)).Value;

        // Assert
        loaded.Should().NotBeNull();
        loaded!.Windows.Should().BeEquivalentTo(initial.Windows);
        loaded.MaxConcurrentAnalysisJobs.Should().Be(3);
        loaded.LowPriorityFfmpeg.Should().BeFalse();
        loaded.Override.Should().Be(JobScheduleOverride.PauseUntil(Now.AddHours(4)));
        loaded.UpdatedAt.Should().Be(Now);

        // Upsert replaces the singleton row with an indefinite RunNow override and empty windows.
        var updated = JobSchedule.Create(
            [],
            maxConcurrentAnalysisJobs: 1,
            lowPriorityFfmpeg: true,
            activeOverride: JobScheduleOverride.RunNow(null),
            updatedAt: Now.AddMinutes(10)).Value;

        await store.SaveAsync(updated, Cancel);
        var reloaded = (await store.GetAsync(Cancel)).Value;

        reloaded.Should().NotBeNull();
        reloaded!.Windows.Should().BeEmpty();
        reloaded.MaxConcurrentAnalysisJobs.Should().Be(1);
        reloaded.LowPriorityFfmpeg.Should().BeTrue();
        reloaded.Override.Should().Be(JobScheduleOverride.RunNow(null));
        reloaded.UpdatedAt.Should().Be(Now.AddMinutes(10));
    }

    /// <summary>Verifies that an empty server reports no existing data, and a library makes it an existing server (H1).</summary>
    [Fact]
    public async Task HasExistingData_EmptyThenWithLibrary_ChangesFromFalseToTrue()
    {
        // Arrange
        var store = await GetAsync<IJobScheduleStore>();

        // Act
        var empty = await store.HasExistingDataAsync(Cancel);
        await SeedLibraryAsync();
        var withLibrary = await store.HasExistingDataAsync(Cancel);

        // Assert
        empty.Should().BeFalse();
        withLibrary.Should().BeTrue();
    }
}
