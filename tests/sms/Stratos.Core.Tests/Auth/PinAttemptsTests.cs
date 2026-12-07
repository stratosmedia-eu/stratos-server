// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth;

namespace Stratos.Core.Tests.Auth;

/// <summary>Tests the wrong-PIN counter and its lock (DECISIONS.md D-16: five wrong PINs lock for 15 minutes).</summary>
public sealed class PinAttemptsTests
{
    private static readonly DateTimeOffset _start = new(2026, 10, 12, 20, 0, 0, TimeSpan.Zero);
    private readonly FixedTimeProvider _time = new(_start);
    private readonly Guid _profile = Guid.CreateVersion7();

    /// <summary>Verifies that four wrong PINs lock nothing and the fifth locks, for this profile only.</summary>
    [Fact]
    public void RecordFailure_FifthInARow_LocksOnlyThatProfile()
    {
        // Arrange
        var attempts = new PinAttempts(_time);
        var other = Guid.CreateVersion7();

        // Act
        var firstFour = Enumerable.Range(0, PinPolicy.MaxFailures - 1).Select(_ => attempts.RecordFailure(_profile)).ToArray();
        var lockedAfterFour = attempts.IsLocked(_profile);
        var fifth = attempts.RecordFailure(_profile);

        // Assert
        firstFour.Should().AllBeEquivalentTo(false);
        lockedAfterFour.Should().BeFalse();
        fifth.Should().BeTrue();
        attempts.IsLocked(_profile).Should().BeTrue();
        attempts.IsLocked(other).Should().BeFalse();
    }

    /// <summary>Verifies that the lock lasts 15 minutes to the second, and that a new count of five starts afterwards.</summary>
    [Fact]
    public void IsLocked_AfterTheLockDuration_IsOpenAgainWithAFreshCount()
    {
        // Arrange
        var attempts = new PinAttempts(_time);
        Lock(attempts);

        // Act
        _time.UtcNow = _start + PinPolicy.LockDuration - TimeSpan.FromSeconds(1);
        var justBefore = attempts.IsLocked(_profile);
        _time.UtcNow = _start + PinPolicy.LockDuration;
        var atTheEnd = attempts.IsLocked(_profile);
        var nextFailure = attempts.RecordFailure(_profile);

        // Assert
        justBefore.Should().BeTrue();
        atTheEnd.Should().BeFalse();
        nextFailure.Should().BeFalse("one wrong PIN after a lock is the first of a new five");
        Enumerable.Range(0, PinPolicy.MaxFailures - 2).Select(_ => attempts.RecordFailure(_profile)).ToArray().Should().AllBeEquivalentTo(false);
        attempts.RecordFailure(_profile).Should().BeTrue();
    }

    /// <summary>Verifies that a reset ends a lock at once and also clears a count that had not locked yet.</summary>
    [Fact]
    public void Reset_LockedOrCounting_StartsFromZero()
    {
        // Arrange
        var attempts = new PinAttempts(_time);
        Lock(attempts);

        // Act
        attempts.Reset(_profile);
        var lockedAfterReset = attempts.IsLocked(_profile);
        var four = Enumerable.Range(0, PinPolicy.MaxFailures - 1).Select(_ => attempts.RecordFailure(_profile)).ToArray();
        attempts.Reset(_profile);
        var afterSecondReset = attempts.RecordFailure(_profile);

        // Assert
        lockedAfterReset.Should().BeFalse();
        four.Should().AllBeEquivalentTo(false);
        afterSecondReset.Should().BeFalse();
    }

    /// <summary>Verifies that many requests at once cannot get more than the allowed tries: the count is exact under contention.</summary>
    [Fact]
    public void RecordFailure_ManyAtOnce_LocksExactlyOnce()
    {
        // Arrange
        var attempts = new PinAttempts(_time);
        var locked = 0;

        // Act
        Parallel.For(0, PinPolicy.MaxFailures, _ =>
        {
            if (attempts.RecordFailure(_profile))
            {
                Interlocked.Increment(ref locked);
            }
        });

        // Assert
        locked.Should().Be(1);
        attempts.IsLocked(_profile).Should().BeTrue();
    }

    private void Lock(PinAttempts attempts)
    {
        for (var failure = 0; failure < PinPolicy.MaxFailures; failure++)
        {
            attempts.RecordFailure(_profile);
        }
    }
}
