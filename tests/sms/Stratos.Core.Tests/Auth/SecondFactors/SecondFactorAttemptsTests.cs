// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth.SecondFactors;

namespace Stratos.Core.Tests.Auth.SecondFactors;

/// <summary>Tests the per-account lock on authenticator codes (AUTH-07 review): ten wrong codes lock, a reset unlocks.</summary>
public sealed class SecondFactorAttemptsTests
{
    /// <summary>Verifies that nine wrong codes leave entry open, the tenth locks it, and only for that account.</summary>
    [Fact]
    public void RecordFailure_TenTimes_LocksOnlyThatAccount()
    {
        // Arrange
        var attempts = new SecondFactorAttempts();
        var account = Samples.NewId();
        var other = Samples.NewId();
        for (var index = 0; index < SecondFactorAttempts.MaxFailures - 1; index++)
        {
            attempts.RecordFailure(account);
        }

        var beforeTenth = attempts.IsLocked(account);

        // Act
        attempts.RecordFailure(account);

        // Assert
        beforeTenth.Should().BeFalse();
        attempts.IsLocked(account).Should().BeTrue();
        attempts.IsLocked(other).Should().BeFalse();
    }

    /// <summary>Verifies that a reset (a right code, or a password sign-in) unlocks and starts counting again.</summary>
    [Fact]
    public void Reset_AfterLock_UnlocksAndCountsAgain()
    {
        // Arrange
        var attempts = new SecondFactorAttempts();
        var account = Samples.NewId();
        for (var index = 0; index < SecondFactorAttempts.MaxFailures; index++)
        {
            attempts.RecordFailure(account);
        }

        // Act
        attempts.Reset(account);
        attempts.RecordFailure(account);

        // Assert
        attempts.IsLocked(account).Should().BeFalse();
    }
}
