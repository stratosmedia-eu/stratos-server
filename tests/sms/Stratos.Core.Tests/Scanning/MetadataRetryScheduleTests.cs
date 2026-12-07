// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Scanning;

namespace Stratos.Core.Tests.Scanning;

/// <summary>Tests for the wait between metadata lookups of an unmatched item (GAPS #101).</summary>
public sealed class MetadataRetryScheduleTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 25, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that the delay matches the schedule: 1 hour, 6 hours, then 24 hours (daily) for later attempts.</summary>
    /// <param name="attempts">How many lookups found nothing so far.</param>
    /// <param name="expectedHours">The expected delay in hours.</param>
    [Theory]
    [InlineData(int.MinValue, 1)]
    [InlineData(-1, 1)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(2, 6)]
    [InlineData(3, 24)]
    [InlineData(4, 24)]
    [InlineData(10, 24)]
    [InlineData(29, 24)]
    [InlineData(30, 24)]
    [InlineData(100, 24)]
    [InlineData(int.MaxValue, 24)]
    public void Delay_ReturnsExpectedInterval(int attempts, int expectedHours)
    {
        // Act
        var delay = MetadataRetrySchedule.Delay(attempts);

        // Assert
        delay.Should().Be(TimeSpan.FromHours(expectedHours));
    }

    /// <summary>Verifies the schedule: 1 hour, 6 hours, then 24 hours for every later try below the cap.</summary>
    /// <param name="attempts">How many lookups found nothing.</param>
    /// <param name="hours">The expected wait in hours.</param>
    [Theory]
    [InlineData(int.MinValue, 1)]
    [InlineData(-1, 1)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(2, 6)]
    [InlineData(3, 24)]
    [InlineData(4, 24)]
    [InlineData(15, 24)]
    [InlineData(29, 24)]
    public void NextAttemptAt_BelowTheCap_FollowsTheSchedule(int attempts, int hours)
    {
        // Act
        var next = MetadataRetrySchedule.NextAttemptAt(_now, attempts);

        // Assert
        next.Should().Be(_now.AddHours(hours));
    }

    /// <summary>Verifies that an item that reached or exceeded the cap gets no further retry.</summary>
    /// <param name="attempts">The attempt count at or above the cap.</param>
    [Theory]
    [InlineData(MetadataRetrySchedule.MaxAttempts)]
    [InlineData(MetadataRetrySchedule.MaxAttempts + 1)]
    [InlineData(50)]
    [InlineData(100)]
    [InlineData(int.MaxValue)]
    public void NextAttemptAt_AtOrAboveTheCap_ReturnsNull(int attempts)
    {
        // Act
        var next = MetadataRetrySchedule.NextAttemptAt(_now, attempts);

        // Assert
        next.Should().BeNull();
    }

    /// <summary>Verifies that the next attempt calculation uses strictly the injected clock without consulting real time.</summary>
    [Fact]
    public void NextAttemptAt_UsesInjectedClockWithoutConsultingRealTime()
    {
        // Arrange
        var pastClock = new DateTimeOffset(1999, 12, 31, 23, 30, 0, TimeSpan.Zero);
        var futureClock = new DateTimeOffset(2050, 6, 15, 12, 0, 0, TimeSpan.Zero);
        var nonUtcClock = new DateTimeOffset(2026, 10, 25, 14, 0, 0, TimeSpan.FromHours(3));
        var leapYearClock = new DateTimeOffset(2024, 2, 28, 23, 0, 0, TimeSpan.Zero);

        // Act & Assert - past clock
        MetadataRetrySchedule.NextAttemptAt(pastClock, 1).Should().Be(pastClock.AddHours(1));
        MetadataRetrySchedule.NextAttemptAt(pastClock, 2).Should().Be(pastClock.AddHours(6));
        MetadataRetrySchedule.NextAttemptAt(pastClock, 3).Should().Be(pastClock.AddHours(24));

        // Act & Assert - future clock
        MetadataRetrySchedule.NextAttemptAt(futureClock, 1).Should().Be(futureClock.AddHours(1));
        MetadataRetrySchedule.NextAttemptAt(futureClock, 2).Should().Be(futureClock.AddHours(6));
        MetadataRetrySchedule.NextAttemptAt(futureClock, 3).Should().Be(futureClock.AddHours(24));

        // Act & Assert - non-UTC clock preserves offset
        var nonUtcResult = MetadataRetrySchedule.NextAttemptAt(nonUtcClock, 1);
        nonUtcResult.Should().NotBeNull();
        nonUtcResult!.Value.Offset.Should().Be(TimeSpan.FromHours(3));
        nonUtcResult.Value.Should().Be(nonUtcClock.AddHours(1));

        // Act & Assert - leap year transition (Feb 28 to Feb 29)
        var leapResult = MetadataRetrySchedule.NextAttemptAt(leapYearClock, 1);
        leapResult.Should().Be(new DateTimeOffset(2024, 2, 29, 0, 0, 0, TimeSpan.Zero));
    }
}
