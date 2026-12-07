// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSec.Cryptography;
using NSubstitute;
using Stratos.Core.Server;
using Stratos.MediaServer.Health;
using Stratos.MediaServer.Identity;
using Stratos.MediaServer.Network;
using Stratos.MediaServer.RelayTunnel;
using Stratos.MediaServer.Security;
using Stratos.MediaServer.Tests.Identity;

namespace Stratos.MediaServer.Tests.RelayTunnel;

/// <summary>
/// Tests how a tunnelled caller is told apart (<c>TUNNEL.md</c> section 7, SEC-AUDIT-POC M1, L1 and L2): each device has its
/// own address, a tunnel is never local, and the server's tunnel certificate does not pile up old key material.
/// </summary>
public sealed class TunnelRemoteCallerTests
{
    private static readonly DateTimeOffset _start = new(2026, 10, 31, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies M1: one tunnelled device's scanner block does not take another device's address with it.</summary>
    [Fact]
    public void Flag_OneTunnelDevice_DoesNotBlockAnotherTunnelDevice()
    {
        // Arrange
        var list = NewList(new ManualTimeProvider(_start));
        var deviceA = Tunnelled(TunnelAddresses.ForDevice("device-key-a"));
        var deviceB = Tunnelled(TunnelAddresses.ForDevice("device-key-b"));

        // Act
        var flagged = list.Flag(deviceA, "signin");

        // Assert
        flagged.Should().BeTrue();
        list.IsBlocked(deviceA).Should().BeTrue();
        list.IsBlocked(deviceB).Should().BeFalse();
        list.CanBlock(deviceB).Should().BeTrue();
    }

    /// <summary>Verifies that outside the tunnel an IPv6 caller is still blocked by its /64, as before.</summary>
    [Fact]
    public void Flag_OrdinaryIpv6Caller_StillBlocksTheWholeSlash64()
    {
        // Arrange
        var list = NewList(new ManualTimeProvider(_start));
        var first = Direct(IPAddress.Parse("2001:db8:1:2::1"));
        var neighbour = Direct(IPAddress.Parse("2001:db8:1:2:dead:beef::2"));

        // Act
        list.Flag(first, "signin");

        // Assert
        list.IsBlocked(neighbour).Should().BeTrue();
    }

    /// <summary>
    /// Verifies L1: a tunnelled request is never the local machine nor on the home network, whatever address it shows, and
    /// the caller the use cases get says so.
    /// </summary>
    /// <param name="address">An address that, on a direct connection, would be the machine or the home network.</param>
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("192.168.1.20")]
    [InlineData("fd00::5")]
    public void RequestOrigin_TunnelledRequest_IsNeverLocal(string address)
    {
        // Arrange
        var context = Tunnelled(IPAddress.Parse(address));

        // Act & Assert
        RequestOrigin.IsLocalMachine(context).Should().BeFalse();
        RequestOrigin.IsLocalNetwork(context).Should().BeFalse();
        RequestOrigin.Describe(context).IsLocalNetwork.Should().BeFalse();
    }

    /// <summary>Verifies that the same addresses are local on a direct connection, so the test above tests the tunnel and not the address.</summary>
    [Fact]
    public void RequestOrigin_DirectRequestFromLoopback_IsLocal()
    {
        // Arrange
        var context = Direct(IPAddress.Loopback);

        // Act & Assert
        RequestOrigin.IsLocalMachine(context).Should().BeTrue();
        RequestOrigin.IsLocalNetwork(context).Should().BeTrue();
    }

    /// <summary>Verifies L2: a certificate is disposed at the renewal after the one that replaced it, never earlier.</summary>
    [Fact]
    public void GetCurrent_SecondRenewal_DisposesThePreviousCertificate()
    {
        // Arrange
        using var key = Key.Create(SignatureAlgorithm.Ed25519, new KeyCreationParameters { ExportPolicy = KeyExportPolicies.AllowPlaintextExport });
        var identity = new KeyIdentity(key);
        var clock = new ManualTimeProvider(_start);
        using var certificates = new ServerTunnelCertificate(identity, clock);
        var first = certificates.GetCurrent().TargetCertificate;
        clock.Advance(TimeSpan.FromHours(25));
        var second = certificates.GetCurrent().TargetCertificate;

        // Act
        var firstStillUsable = IsUsable(first);
        clock.Advance(TimeSpan.FromHours(25));
        var third = certificates.GetCurrent().TargetCertificate;

        // Assert
        firstStillUsable.Should().BeTrue("a handshake in flight may still hold it one renewal after");
        IsUsable(first).Should().BeFalse();
        IsUsable(second).Should().BeTrue();
        IsUsable(third).Should().BeTrue();
    }

    private sealed class KeyIdentity(Key key) : IServerIdentity
    {
        public Guid Id { get; } = Guid.CreateVersion7();

        public string PublicKey => string.Empty;

        public Key IdentityKey => key;

        public byte[] Sign(ReadOnlySpan<byte> data) => SignatureAlgorithm.Ed25519.Sign(key, data);

        public bool Verify(ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature) => SignatureAlgorithm.Ed25519.Verify(key.PublicKey, data, signature);

        public byte[] Sign(KeyPurpose purpose, ReadOnlySpan<byte> data) => throw new NotSupportedException();

        public string KeyIdFor(KeyPurpose purpose) => throw new NotSupportedException();

        public bool Verify(string keyId, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature) => throw new NotSupportedException();
    }

    private static bool IsUsable(X509Certificate2 certificate)
    {
        try
        {
            _ = certificate.RawData;
            return true;
        }
        catch (Exception exception) when (exception is ObjectDisposedException or System.Security.Cryptography.CryptographicException)
        {
            return false;
        }
    }

    private static DefaultHttpContext Direct(IPAddress address)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = address;
        return context;
    }

    private static DefaultHttpContext Tunnelled(IPAddress address)
    {
        var context = Direct(address);
        context.Features.Set(new TunnelConnectionFeature("device-key", TunnelTarget.Media));
        return context;
    }

    private static ScannerBlockList NewList(TimeProvider clock)
    {
        var options = Options.Create(new ScannerOptions());
        var store = Substitute.For<IServerSettingStore>();
        store.GetAsync(default!, default).ReturnsForAnyArgs(Task.FromResult<ServerSetting?>(null));
        return new(options, new ScannerSettings(options, store, clock, new MigrationState()), Options.Create(new NetworkOptions()), clock, NullLogger<ScannerBlockList>.Instance);
    }
}
