// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Text;
using Stratos.MediaServer.MediaInputs;
using Stratos.MediaServer.Tests.Identity;

namespace Stratos.MediaServer.Tests.MediaInputs;

/// <summary>Tests for <see cref="LoopbackMediaLeases"/>: tokens, lifetimes, revocation.</summary>
public sealed class LoopbackMediaLeasesTests
{
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 10, 16, 12, 0, 0, TimeSpan.Zero));

    /// <summary>Verifies that a lease is found with its own token, and that its token carries at least 128 random bits.</summary>
    [Fact]
    public void Find_RightToken_ReturnsLease()
    {
        // Arrange
        var leases = new LoopbackMediaLeases(_time);
        var lease = leases.Issue(RemoteStorageProvider.Root, "Movies/Alpha.mkv", TimeSpan.FromMinutes(5));

        // Act
        var found = leases.Find(lease.Id, lease.Token);

        // Assert
        found.Should().BeSameAs(lease);
        Base64Url.DecodeFromChars(lease.Token).Length.Should().BeGreaterThanOrEqualTo(16);
        lease.Path.Should().Be("Movies/Alpha.mkv");
    }

    /// <summary>Verifies that a wrong, shortened, missing, or other lease's token finds nothing.</summary>
    [Fact]
    public void Find_WrongToken_ReturnsNull()
    {
        // Arrange
        var leases = new LoopbackMediaLeases(_time);
        var lease = leases.Issue(RemoteStorageProvider.Root, "a.mkv", TimeSpan.FromMinutes(5));
        var other = leases.Issue(RemoteStorageProvider.Root, "b.mkv", TimeSpan.FromMinutes(5));

        // Act & Assert
        leases.Find(lease.Id, other.Token).Should().BeNull();
        leases.Find(lease.Id, lease.Token[..^1]).Should().BeNull();
        leases.Find(lease.Id, lease.Token + "A").Should().BeNull();
        leases.Find(lease.Id, null).Should().BeNull();
        leases.Find(lease.Id, string.Empty).Should().BeNull();
        leases.Find(other.Id, lease.Token).Should().BeNull();
        leases.Find("unknown", lease.Token).Should().BeNull();
    }

    /// <summary>Verifies that two leases never share an ID or a token.</summary>
    [Fact]
    public void Issue_TwoLeases_DifferInIdAndToken()
    {
        // Arrange
        var leases = new LoopbackMediaLeases(_time);

        // Act
        var first = leases.Issue(RemoteStorageProvider.Root, "a.mkv", TimeSpan.FromMinutes(5));
        var second = leases.Issue(RemoteStorageProvider.Root, "a.mkv", TimeSpan.FromMinutes(5));

        // Assert
        second.Id.Should().NotBe(first.Id);
        second.Token.Should().NotBe(first.Token);
    }

    /// <summary>Verifies that a lease stops working when its lifetime is over, and is dropped.</summary>
    [Fact]
    public void Find_AfterLifetime_ReturnsNullAndEndsLease()
    {
        // Arrange
        var leases = new LoopbackMediaLeases(_time);
        var lease = leases.Issue(RemoteStorageProvider.Root, "a.mkv", TimeSpan.FromMinutes(5));
        _time.Advance(TimeSpan.FromMinutes(4));
        leases.Find(lease.Id, lease.Token).Should().BeSameAs(lease);

        // Act
        _time.Advance(TimeSpan.FromMinutes(1));

        // Assert
        leases.Find(lease.Id, lease.Token).Should().BeNull();
        lease.Ended.IsCancellationRequested.Should().BeTrue();
        leases.Count.Should().Be(0);
    }

    /// <summary>Verifies that issuing a lease drops the expired ones nobody asked for again.</summary>
    [Fact]
    public void Issue_ExpiredLeasesPresent_SweepsThem()
    {
        // Arrange
        var leases = new LoopbackMediaLeases(_time);
        var old = leases.Issue(RemoteStorageProvider.Root, "a.mkv", TimeSpan.FromMinutes(1));
        _time.Advance(TimeSpan.FromMinutes(2));

        // Act
        leases.Issue(RemoteStorageProvider.Root, "b.mkv", TimeSpan.FromMinutes(1));

        // Assert
        leases.Count.Should().Be(1);
        old.Ended.IsCancellationRequested.Should().BeTrue();
    }

    /// <summary>Verifies that a revoked lease is no longer found and signals its end, and that revoking twice is harmless.</summary>
    [Fact]
    public void Revoke_OpenLease_EndsIt()
    {
        // Arrange
        var leases = new LoopbackMediaLeases(_time);
        var lease = leases.Issue(RemoteStorageProvider.Root, "a.mkv", TimeSpan.FromMinutes(5));
        var ended = false;
        using var registration = lease.Ended.Register(() => ended = true);

        // Act
        leases.Revoke(lease);
        leases.Revoke(lease);

        // Assert
        ended.Should().BeTrue();
        leases.Find(lease.Id, lease.Token).Should().BeNull();
        var register = () => lease.Ended.Register(() => { });
        register.Should().NotThrow("a request that found the lease just before it ended can still register");
    }
}
