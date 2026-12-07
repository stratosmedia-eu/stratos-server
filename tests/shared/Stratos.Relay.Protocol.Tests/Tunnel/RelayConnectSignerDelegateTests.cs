// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSec.Cryptography;

namespace Stratos.Relay.Protocol.Tests.Tunnel;

/// <summary>Tests the signer that takes a public key and a signing delegate (a device key kept in a client's secure store).</summary>
public sealed class RelayConnectSignerDelegateTests : IDisposable
{
    private const string RelayId = "eu-fra-1.relay.example.org";
    private readonly ManualTimeProvider _clock = new();
    private readonly Key _key = Key.Create(SignatureAlgorithm.Ed25519);
    private readonly Guid _serverId = Guid.CreateVersion7();

    /// <inheritdoc/>
    public void Dispose() => _key.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private byte[] PublicKeyBytes => _key.PublicKey.Export(KeyBlobFormat.RawPublicKey);

    /// <summary>Verifies a tunnel request signed through a delegate is the same as one signed with the key itself (Ed25519 is deterministic) and the relay accepts it.</summary>
    [Fact]
    public void TryAnswerTunnel_Delegate_SameAnswerAsKeySigner()
    {
        // Arrange
        var challenge = new RelayRegistrationVerifier(RelayId, _clock).Begin();
        var withKey = new RelayConnectSigner(_key, RelayId, _clock);
        var withDelegate = new RelayConnectSigner(PublicKeyBytes, transcript => SignatureAlgorithm.Ed25519.Sign(_key, transcript), RelayId, _clock);

        // Act
        withKey.TryAnswerTunnel(challenge.Hello, _serverId, out var expected, out _, Ct).Should().BeTrue();
        withDelegate.TryAnswerTunnel(challenge.Hello, _serverId, out var answer, out _, Ct).Should().BeTrue();
        var ok = challenge.TryVerifyTunnel(answer!, out var request, out var error);

        // Assert
        ok.Should().BeTrue(error?.Message);
        answer.Should().Be(expected);
        withDelegate.PublicKey.Should().Be(withKey.PublicKey);
        request!.ClientKey.ToArray().Should().Equal(PublicKeyBytes);
    }

    /// <summary>Verifies a delegate that returns something other than a 64-byte signature is refused, not sent.</summary>
    [Fact]
    public void TryAnswerTunnel_ShortSignature_Throws()
    {
        // Arrange
        var challenge = new RelayRegistrationVerifier(RelayId, _clock).Begin();
        var signer = new RelayConnectSigner(PublicKeyBytes, _ => new byte[10], RelayId, _clock);

        // Act
        var act = () => signer.TryAnswerTunnel(challenge.Hello, _serverId, out _, out _, Ct);

        // Assert
        act.Should().Throw<InvalidOperationException>();
    }

    /// <summary>Verifies the guards of the delegate constructor: key length, relay ID, delegate.</summary>
    [Fact]
    public void Constructor_BadArguments_Throw()
    {
        // Act
        var shortKey = () => new RelayConnectSigner(new byte[31], _ => new byte[64], RelayId, _clock);
        var badRelay = () => new RelayConnectSigner(PublicKeyBytes, _ => new byte[64], "Not A Host", _clock);
        var noSigner = () => new RelayConnectSigner(PublicKeyBytes, null!, RelayId, _clock);

        // Assert
        shortKey.Should().Throw<ArgumentException>();
        badRelay.Should().Throw<ArgumentException>();
        noSigner.Should().Throw<ArgumentNullException>();
    }
}
