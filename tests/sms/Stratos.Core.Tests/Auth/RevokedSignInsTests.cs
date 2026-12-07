// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth.SignIns;

namespace Stratos.Core.Tests.Auth;

/// <summary>Tests the in-memory list of ended sign-ins (DECISIONS.md D-16).</summary>
public sealed class RevokedSignInsTests
{
    private static readonly DateTimeOffset _start = new(2026, 10, 16, 18, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that an ended sign-in is listed for as long as one of its access tokens can still be valid, and not after.</summary>
    [Fact]
    public void Contains_DuringAndAfterTheRevocationMemory_AnswersAccordingly()
    {
        // Arrange
        var time = new FixedTimeProvider(_start);
        var revoked = new RevokedSignIns(time);
        var ended = Guid.CreateVersion7();
        var other = Guid.CreateVersion7();

        // Act
        revoked.Add(ended);
        var atOnce = revoked.Contains(ended);
        time.UtcNow = _start + SignInLifetimes.RevocationMemory - TimeSpan.FromSeconds(1);
        var justBefore = revoked.Contains(ended);
        time.UtcNow = _start + SignInLifetimes.RevocationMemory;
        var afterwards = revoked.Contains(ended);

        // Assert
        atOnce.Should().BeTrue();
        justBefore.Should().BeTrue();
        afterwards.Should().BeFalse();
        revoked.Contains(other).Should().BeFalse();
        SignInLifetimes.RevocationMemory.Should().BeGreaterThanOrEqualTo(TimeSpan.FromMinutes(15), "an access token lives 15 minutes");
    }

    /// <summary>
    /// Verifies ending a profile's tokens (SEC-R4, M1): every access token for that profile issued until then, to the
    /// millisecond, is refused, of any sign-in; later ones, tokens for another profile or without one, and the sign-ins
    /// themselves are not; and the memory ends with the access tokens' lifetime.
    /// </summary>
    [Fact]
    public void Contains_ProfileTokensEnded_RefusesOnlyThatProfilesEarlierTokens()
    {
        // Arrange
        var time = new FixedTimeProvider(_start.AddMilliseconds(400));
        var revoked = new RevokedSignIns(time);
        var signIn = Guid.CreateVersion7();
        var movedOn = Guid.CreateVersion7();
        var profile = Guid.CreateVersion7();

        // Act
        revoked.EndProfileTokens(profile);

        // Assert
        revoked.Contains(signIn, profile, _start.AddMinutes(-5)).Should().BeTrue();
        revoked.Contains(movedOn, profile, _start.AddMinutes(-1)).Should().BeTrue("a sign-in that moved on keeps no old token");
        revoked.Contains(signIn, profile, _start.AddMilliseconds(400)).Should().BeTrue("the same millisecond may be just before");
        revoked.Contains(signIn, profile, _start.AddMilliseconds(401)).Should().BeFalse("a token chosen again just after works");
        revoked.Contains(signIn, Guid.CreateVersion7(), _start).Should().BeFalse();
        revoked.Contains(signIn, null, _start).Should().BeFalse();
        revoked.Contains(signIn).Should().BeFalse();
        time.UtcNow = _start.AddMilliseconds(400) + SignInLifetimes.RevocationMemory;
        revoked.Contains(signIn, profile, _start).Should().BeFalse();
    }

    /// <summary>Verifies that an ended sign-in refuses its access tokens whatever their profile.</summary>
    [Fact]
    public void Contains_EndedSignIn_RefusesEveryToken()
    {
        // Arrange
        var revoked = new RevokedSignIns(new FixedTimeProvider(_start));
        var signIn = Guid.CreateVersion7();

        // Act
        revoked.Add(signIn);

        // Assert
        revoked.Contains(signIn, Guid.CreateVersion7(), _start.AddMinutes(1)).Should().BeTrue();
        revoked.Contains(signIn, null, _start.AddMinutes(1)).Should().BeTrue();
    }
}
