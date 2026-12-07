// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth.DeviceSignIns;
using Stratos.Core.Net;
using Stratos.Core.Tests.Plugins;
using Stratos.Sdk.Auth;

namespace Stratos.Core.Tests.Auth.DeviceSignIns;

/// <summary>Tests the waiting device sign-ins (AUTH-07): codes, one use, expiry, the poll interval and the limits.</summary>
public sealed class DeviceSignInRequestsTests
{
    private static readonly DateTimeOffset _start = new(2026, 10, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly CallerOrigin _tv = new("192.0.2.10", true);

    /// <summary>Verifies the codes: an eight-letter user code from the RFC 8628 alphabet, a long device code, five minutes, five seconds.</summary>
    [Fact]
    public void Start_NewDevice_GivesShortUserCodeAndLongDeviceCode()
    {
        // Arrange
        var requests = new DeviceSignInRequests(new ManualTimeProvider(_start));

        // Act
        var started = requests.Start(Guid.CreateVersion7(), "Living room TV", "SMP", "1.0", _tv);

        // Assert
        started.IsSuccess.Should().BeTrue();
        started.Value.UserCode.Should().HaveLength(DeviceUserCode.Length).And.Match(code => code.All(letter => DeviceUserCode.Alphabet.Contains(letter)));
        started.Value.DeviceCode.Length.Should().BeGreaterThanOrEqualTo(43);
        started.Value.ExpiresAt.Should().Be(_start.AddMinutes(5));
        started.Value.Interval.Should().Be(TimeSpan.FromSeconds(5));
    }

    /// <summary>Verifies that a poll before any answer is pending, and that the waiting device can be found by its user code.</summary>
    [Fact]
    public void Poll_BeforeAnswer_IsPendingAndDeviceIsFound()
    {
        // Arrange
        var clock = new ManualTimeProvider(_start);
        var requests = new DeviceSignInRequests(clock);
        var started = requests.Start(Guid.CreateVersion7(), "Living room TV", "SMP", "1.0", _tv).Value;
        clock.Advance(TimeSpan.FromSeconds(5));

        // Act
        var poll = requests.Poll(started.DeviceCode);

        // Assert
        poll.State.Should().Be(DeviceSignInState.Pending);
        requests.Find(started.UserCode)!.Name.Should().Be("Living room TV");
    }

    /// <summary>Verifies one use: the approval works once, the first poll after it takes the grant, the next one finds nothing.</summary>
    [Fact]
    public void Approve_ThenPollTwice_SecondPollFindsNothing()
    {
        // Arrange
        var clock = new ManualTimeProvider(_start);
        var requests = new DeviceSignInRequests(clock);
        var started = requests.Start(Guid.CreateVersion7(), "Living room TV", "SMP", "1.0", _tv).Value;
        var accountId = Guid.CreateVersion7();

        // Act
        var first = requests.Approve(started.UserCode, accountId);
        var second = requests.Approve(started.UserCode, Guid.CreateVersion7());
        clock.Advance(TimeSpan.FromSeconds(5));
        var taken = requests.Poll(started.DeviceCode);
        clock.Advance(TimeSpan.FromSeconds(5));
        var again = requests.Poll(started.DeviceCode);

        // Assert
        first.Should().BeTrue();
        second.Should().BeFalse();
        requests.Find(started.UserCode).Should().BeNull();
        taken.State.Should().Be(DeviceSignInState.Approved);
        taken.AccountId.Should().Be(accountId);
        again.State.Should().Be(DeviceSignInState.Expired);
    }

    /// <summary>Verifies that a refused request answers denied once and is gone afterwards.</summary>
    [Fact]
    public void Deny_ThenPoll_IsDeniedOnce()
    {
        // Arrange
        var clock = new ManualTimeProvider(_start);
        var requests = new DeviceSignInRequests(clock);
        var started = requests.Start(Guid.CreateVersion7(), "Living room TV", "SMP", "1.0", _tv).Value;

        // Act
        requests.Deny(started.UserCode).Should().BeTrue();
        clock.Advance(TimeSpan.FromSeconds(5));
        var denied = requests.Poll(started.DeviceCode);
        clock.Advance(TimeSpan.FromSeconds(5));
        var after = requests.Poll(started.DeviceCode);

        // Assert
        denied.State.Should().Be(DeviceSignInState.Denied);
        after.State.Should().Be(DeviceSignInState.Expired);
    }

    /// <summary>Verifies that after five minutes neither the approval nor the poll works.</summary>
    [Fact]
    public void ApproveAndPoll_AfterFiveMinutes_AreRefused()
    {
        // Arrange
        var clock = new ManualTimeProvider(_start);
        var requests = new DeviceSignInRequests(clock);
        var started = requests.Start(Guid.CreateVersion7(), "Living room TV", "SMP", "1.0", _tv).Value;
        clock.Advance(TimeSpan.FromMinutes(5));

        // Act
        var approved = requests.Approve(started.UserCode, Guid.CreateVersion7());
        var poll = requests.Poll(started.DeviceCode);

        // Assert
        approved.Should().BeFalse();
        poll.State.Should().Be(DeviceSignInState.Expired);
    }

    /// <summary>Verifies the interval: a poll that comes too soon gets slow-down and makes the interval five seconds longer.</summary>
    [Fact]
    public void Poll_TooSoon_SlowsDownAndGrowsTheInterval()
    {
        // Arrange
        var clock = new ManualTimeProvider(_start);
        var requests = new DeviceSignInRequests(clock);
        var started = requests.Start(Guid.CreateVersion7(), "Living room TV", "SMP", "1.0", _tv).Value;

        // Act
        clock.Advance(TimeSpan.FromSeconds(1));
        var tooSoon = requests.Poll(started.DeviceCode);
        clock.Advance(TimeSpan.FromSeconds(5));
        var stillTooSoon = requests.Poll(started.DeviceCode);
        clock.Advance(TimeSpan.FromSeconds(15));
        var onTime = requests.Poll(started.DeviceCode);

        // Assert
        tooSoon.State.Should().Be(DeviceSignInState.SlowDown);
        stillTooSoon.State.Should().Be(DeviceSignInState.SlowDown);
        onTime.State.Should().Be(DeviceSignInState.Pending);
    }

    /// <summary>Verifies that a poll up to one second early still counts as on time (TV timers are not exact).</summary>
    [Fact]
    public void Poll_SlightlyEarly_IsNotTooSoon()
    {
        // Arrange
        var clock = new ManualTimeProvider(_start);
        var requests = new DeviceSignInRequests(clock);
        var started = requests.Start(Guid.CreateVersion7(), "Living room TV", "SMP", "1.0", _tv).Value;
        clock.Advance(TimeSpan.FromSeconds(4.2));

        // Act
        var poll = requests.Poll(started.DeviceCode);

        // Assert
        poll.State.Should().Be(DeviceSignInState.Pending);
    }

    /// <summary>Verifies the cap of five open requests per address; another address still gets one.</summary>
    [Fact]
    public void Start_SixthFromOneAddress_IsRefused()
    {
        // Arrange
        var requests = new DeviceSignInRequests(new ManualTimeProvider(_start));
        for (var index = 0; index < DeviceSignInRequests.MaxOpenPerAddress; index++)
        {
            requests.Start(Guid.CreateVersion7(), "TV", "SMP", "1.0", _tv).IsSuccess.Should().BeTrue();
        }

        // Act
        var sixth = requests.Start(Guid.CreateVersion7(), "TV", "SMP", "1.0", _tv);
        var other = requests.Start(Guid.CreateVersion7(), "TV", "SMP", "1.0", new CallerOrigin("192.0.2.11", true));

        // Assert
        sixth.Error.Should().Be(DeviceSignInErrors.TooManyRequests);
        other.IsSuccess.Should().BeTrue();
    }

    /// <summary>Verifies that unknown, empty, and oversized device codes read as expired and never throw.</summary>
    /// <param name="deviceCode">A device code no request has.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-device-code")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void Poll_UnknownDeviceCode_IsExpired(string? deviceCode)
    {
        // Arrange
        var requests = new DeviceSignInRequests(new ManualTimeProvider(_start));

        // Act
        var poll = requests.Poll(deviceCode);

        // Assert
        poll.State.Should().Be(DeviceSignInState.Expired);
    }

    /// <summary>Verifies that the codes clients act on are the same in the SDK and in the server's errors.</summary>
    [Fact]
    public void ErrorCodes_SdkConstants_MatchTheServerErrors()
    {
        // Assert
        DeviceSignInErrors.AuthorizationPending.Code.Should().Be(DeviceSignInErrorCodes.AuthorizationPending);
        DeviceSignInErrors.SlowDown.Code.Should().Be(DeviceSignInErrorCodes.SlowDown);
        DeviceSignInErrors.AccessDenied.Code.Should().Be(DeviceSignInErrorCodes.AccessDenied);
        DeviceSignInErrors.ExpiredToken.Code.Should().Be(DeviceSignInErrorCodes.ExpiredToken);
        DeviceSignInErrors.UserCodeNotFound.Code.Should().Be(DeviceSignInErrorCodes.UserCodeNotFound);
        DeviceSignInErrors.SecondFactorRequired.Code.Should().Be(DeviceSignInErrorCodes.SecondFactorRequired);
        DeviceSignInErrors.SecondFactorInvalid.Code.Should().Be(DeviceSignInErrorCodes.SecondFactorInvalid);
        DeviceSignInErrors.SecondFactorLocked.Code.Should().Be(DeviceSignInErrorCodes.SecondFactorLocked);
    }

    /// <summary>Verifies how the per-address limit groups addresses: IPv4 as is, IPv6 by its /64, mapped IPv4 as IPv4, a tunnelled device's discard-prefix address (100::/64) whole.</summary>
    /// <param name="address">A client address.</param>
    /// <param name="group">The group it counts in.</param>
    [Theory]
    [InlineData("192.0.2.10", "192.0.2.10")]
    [InlineData("2001:db8:1:2:aaaa::1", "20010DB800010002/64")]
    [InlineData("2001:db8:1:2:ffff:ffff:ffff:ffff", "20010DB800010002/64")]
    [InlineData("::ffff:192.0.2.10", "192.0.2.10")]
    [InlineData("100::1", "100::1")]
    [InlineData("100::dead:beef:1:2", "100::dead:beef:1:2")]
    [InlineData(null, "?")]
    public void AddressGroup_Address_CountsByItsGroup(string? address, string group)
    {
        // Act & Assert
        DeviceSignInRequests.AddressGroup(address).Should().Be(group);
    }

    /// <summary>Verifies that one IPv6 /64 gets five open requests in all, however many addresses it uses; the next /64 gets its own.</summary>
    [Fact]
    public void Start_SixthFromOneIpv6Slash64_IsRefused()
    {
        // Arrange
        var requests = new DeviceSignInRequests(new ManualTimeProvider(_start));
        for (var index = 1; index <= DeviceSignInRequests.MaxOpenPerAddress; index++)
        {
            requests.Start(Guid.CreateVersion7(), "TV", "SMP", "1.0", new CallerOrigin($"2001:db8:1:2::{index:x}", false)).IsSuccess.Should().BeTrue();
        }

        // Act
        var sameSlash64 = requests.Start(Guid.CreateVersion7(), "TV", "SMP", "1.0", new CallerOrigin("2001:db8:1:2:dead:beef:0:1", false));
        var nextSlash64 = requests.Start(Guid.CreateVersion7(), "TV", "SMP", "1.0", new CallerOrigin("2001:db8:1:3::1", false));

        // Assert
        sameSlash64.Error.Should().Be(DeviceSignInErrors.TooManyRequests);
        nextSlash64.IsSuccess.Should().BeTrue();
    }

    /// <summary>
    /// Verifies SEC-AUDIT-POC M1: tunnelled devices (addresses in 100::/64, one per device key) count one by one. One device
    /// that fills its five slots is refused while another device's first request is accepted.
    /// </summary>
    [Fact]
    public void Start_SixthFromOneTunnelDevice_IsRefusedButAnotherTunnelDeviceStarts()
    {
        // Arrange
        var requests = new DeviceSignInRequests(new ManualTimeProvider(_start));
        for (var index = 1; index <= DeviceSignInRequests.MaxOpenPerAddress; index++)
        {
            requests.Start(Guid.CreateVersion7(), "TV", "SMP", "1.0", new CallerOrigin("100::a1b2:c3d4:e5f6:1", false)).IsSuccess.Should().BeTrue();
        }

        // Act
        var sameDevice = requests.Start(Guid.CreateVersion7(), "TV", "SMP", "1.0", new CallerOrigin("100::a1b2:c3d4:e5f6:1", false));
        var otherDevice = requests.Start(Guid.CreateVersion7(), "TV", "SMP", "1.0", new CallerOrigin("100::7:8:9:2", false));

        // Assert
        sameDevice.Error.Should().Be(DeviceSignInErrors.TooManyRequests);
        otherDevice.IsSuccess.Should().BeTrue();
    }

    /// <summary>Verifies the home-network reserve: once callers outside fill their share, they are refused while a TV at home still starts.</summary>
    [Fact]
    public void Start_RemoteShareFull_HomeCallerStillStarts()
    {
        // Arrange
        var requests = new DeviceSignInRequests(new ManualTimeProvider(_start));
        for (var index = 0; index < DeviceSignInRequests.MaxOpen - DeviceSignInRequests.ReservedForHomeNetwork; index++)
        {
            requests.Start(Guid.CreateVersion7(), "TV", "SMP", "1.0", new CallerOrigin($"198.51.{index / 250}.{index % 250}", false)).IsSuccess.Should().BeTrue();
        }

        // Act
        var remote = requests.Start(Guid.CreateVersion7(), "TV", "SMP", "1.0", new CallerOrigin("203.0.113.99", false));
        var home = requests.Start(Guid.CreateVersion7(), "TV", "SMP", "1.0", _tv);

        // Assert
        remote.Error.Should().Be(DeviceSignInErrors.TooManyRequests);
        home.IsSuccess.Should().BeTrue();
    }
}
