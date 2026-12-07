// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol.Tests;

/// <summary>Tests the private relay's shared secret and its per-connection proof (SMRS-04).</summary>
public sealed class RelayAccessSecretTests
{
    private const string RelayId = "home.relay.example.org";
    private const string Secret = "correct horse battery staple";

    private static byte[] Nonce(byte fill) => Enumerable.Repeat(fill, RelayProtocol.NonceBytes).ToArray();

    /// <summary>
    /// Verifies that the proof of the right secret verifies, and that it is bound to the relay ID and the nonce.
    /// </summary>
    [Fact]
    public void Verify_RightSecret_TrueOnlyForSameRelayAndNonce()
    {
        // Arrange
        var secret = new RelayAccessSecret(Secret);
        var proof = secret.ComputeProof(RelayId, Nonce(1));

        // Act & Assert
        proof.Should().HaveCount(RelayProtocol.AccessProofBytes);
        secret.Verify(RelayId, Nonce(1), proof).Should().BeTrue();
        secret.Verify(RelayId, Nonce(2), proof).Should().BeFalse();
        secret.Verify("other.relay.example.org", Nonce(1), proof).Should().BeFalse();
    }

    /// <summary>
    /// Verifies that a proof made with another secret, no proof, and a proof of the wrong length are refused.
    /// </summary>
    [Fact]
    public void Verify_WrongMissingOrShortProof_False()
    {
        // Arrange
        var secret = new RelayAccessSecret(Secret);
        var wrong = new RelayAccessSecret(Secret + "!").ComputeProof(RelayId, Nonce(1));

        // Act & Assert
        secret.Verify(RelayId, Nonce(1), wrong).Should().BeFalse();
        secret.Verify(RelayId, Nonce(1), null).Should().BeFalse();
        secret.Verify(RelayId, Nonce(1), new byte[16]).Should().BeFalse();
    }

    /// <summary>
    /// Verifies that a secret shorter than the minimum is refused with a message that does not contain it.
    /// </summary>
    [Fact]
    public void Constructor_ShortSecret_ThrowsWithoutTheSecret()
    {
        // Act
        var act = () => new RelayAccessSecret("short-secret");

        // Assert
        act.Should().Throw<ArgumentException>().Which.Message.Should().NotContain("short-secret");
    }

    /// <summary>
    /// Verifies that the secret's text form and a record that holds it print nothing of the secret.
    /// </summary>
    [Fact]
    public void ToString_SecretAndSettingsRecord_NeverContainSecret()
    {
        // Arrange
        var secret = new RelayAccessSecret(Secret);
        var settings = new RelayServerSettings(new Uri("wss://home.relay.example.org/relay"), RelayId, Guid.CreateVersion7()) { AccessSecret = secret };

        // Act
        var texts = new[] { secret.ToString(), settings.ToString() };

        // Assert
        texts.Should().AllSatisfy(text => text.Should().NotContain(Secret));
    }
}
