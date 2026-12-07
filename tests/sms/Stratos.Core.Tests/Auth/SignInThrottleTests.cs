// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth.SignIns;

namespace Stratos.Core.Tests.Auth;

/// <summary>Tests the sign-in throttle: delays that grow, no lockout (DECISIONS.md D-16).</summary>
public sealed class SignInThrottleTests
{
    private const string Email = "ana@example.test";
    private const string Home = "192.0.2.10";
    private const string Elsewhere = "198.51.100.20";
    private static readonly DateTimeOffset _start = new(2026, 10, 16, 18, 0, 0, TimeSpan.Zero);

    private readonly FixedTimeProvider _time = new(_start);

    /// <summary>Verifies the delay from one address: five free failures, then 1, 2, 4 … seconds, never more than a minute, and the attempt is free again once the delay has passed.</summary>
    [Fact]
    public void RetryAfter_FailuresFromOneAddress_DoublesUpToAMinute()
    {
        // Arrange
        var throttle = new SignInThrottle(_time);

        // Act
        var free = new List<TimeSpan>();
        for (var failure = 0; failure < SignInThrottle.FreeFailuresPerAddress; failure++)
        {
            free.Add(throttle.RetryAfter(Email, Home));
            throttle.RecordFailure(Email, Home);
        }

        var delays = new List<TimeSpan>();
        for (var failure = 0; failure < 10; failure++)
        {
            var wait = throttle.RetryAfter(Email, Home);
            delays.Add(wait);
            _time.UtcNow += wait;
            throttle.RetryAfter(Email, Home).Should().Be(TimeSpan.Zero, "the wait is over");
            throttle.RecordFailure(Email, Home);
        }

        // Assert
        free.Should().AllBeEquivalentTo(TimeSpan.Zero);
        delays.Select(delay => (int)delay.TotalSeconds).Should().Equal(1, 2, 4, 8, 16, 32, 60, 60, 60, 60);
    }

    /// <summary>Verifies that the address's counter is cleared by a success, and that another address is not slowed by it.</summary>
    [Fact]
    public void RecordSuccess_AfterFailures_ClearsOnlyThatAddress()
    {
        // Arrange
        var throttle = new SignInThrottle(_time);
        for (var failure = 0; failure < SignInThrottle.FreeFailuresPerAddress; failure++)
        {
            throttle.RecordFailure(Email, Home);
        }

        // Act
        var elsewhere = throttle.RetryAfter(Email, Elsewhere);
        var homeBefore = throttle.RetryAfter(Email, Home);
        throttle.RecordSuccess(Email, Home);
        var homeAfter = throttle.RetryAfter(Email, Home);

        // Assert
        elsewhere.Should().Be(TimeSpan.Zero);
        homeBefore.Should().BeGreaterThan(TimeSpan.Zero);
        homeAfter.Should().Be(TimeSpan.Zero);
    }

    /// <summary>
    /// Verifies the counter of the account from all addresses: a guesser who spreads attempts over many addresses is
    /// slowed after 20 failures, also from a fresh address, and a success does not reset that counter.
    /// </summary>
    [Fact]
    public void RetryAfter_FailuresSpreadOverAddresses_SlowsTheAccount()
    {
        // Arrange
        var throttle = new SignInThrottle(_time);
        for (var failure = 0; failure < SignInThrottle.FreeFailuresPerAccount; failure++)
        {
            throttle.RecordFailure(Email, $"203.0.113.{failure}");
        }

        // Act
        var fromFresh = throttle.RetryAfter(Email, "203.0.113.200");
        throttle.RecordSuccess(Email, "203.0.113.200");
        var afterSuccess = throttle.RetryAfter(Email, "203.0.113.201");
        var otherAccount = throttle.RetryAfter("marko@example.test", "203.0.113.1");

        // Assert
        fromFresh.Should().Be(TimeSpan.FromSeconds(1));
        afterSuccess.Should().Be(TimeSpan.FromSeconds(1));
        otherAccount.Should().Be(TimeSpan.Zero);
    }

    /// <summary>Verifies that counters fade 15 minutes after the last failure, and that the address is matched without regard to the e-mail's case and spaces.</summary>
    [Fact]
    public void RetryAfter_FifteenMinutesLaterOrOtherCasing_IsForgottenOrMatched()
    {
        // Arrange
        var throttle = new SignInThrottle(_time);
        for (var failure = 0; failure < SignInThrottle.FreeFailuresPerAddress + 3; failure++)
        {
            throttle.RecordFailure(Email, Home);
        }

        // Act
        var otherCasing = throttle.RetryAfter(" ANA@Example.test ", Home);
        _time.UtcNow = _start + SignInThrottle.Forget;
        var later = throttle.RetryAfter(Email, Home);

        // Assert
        otherCasing.Should().BeGreaterThan(TimeSpan.Zero);
        later.Should().Be(TimeSpan.Zero);
    }

    /// <summary>Verifies that a caller outside the home network gets fewer free failures than one at home (NET1-04).</summary>
    [Fact]
    public void RetryAfter_RemoteCaller_DelaysAfterFewerFailures()
    {
        // Arrange
        var throttle = new SignInThrottle(_time);
        for (var failure = 0; failure < SignInThrottle.FreeFailuresPerRemoteAddress; failure++)
        {
            throttle.RetryAfter(Email, Elsewhere, isRemote: true).Should().Be(TimeSpan.Zero);
            throttle.RecordFailure(Email, Elsewhere);
        }

        // Act
        var remote = throttle.RetryAfter(Email, Elsewhere, isRemote: true);
        var home = throttle.RetryAfter(Email, Elsewhere, isRemote: false);

        // Assert
        SignInThrottle.FreeFailuresPerRemoteAddress.Should().BeLessThan(SignInThrottle.FreeFailuresPerAddress);
        remote.Should().Be(TimeSpan.FromSeconds(1));
        home.Should().Be(TimeSpan.Zero);
    }
}
