// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSec.Cryptography;

namespace Stratos.Relay.Protocol.Tests;

/// <summary>Tests the registration handshake: the server's signer against the relay's verifier.</summary>
public sealed class RelayRegistrationTests : IDisposable
{
    private const string RelayId = "eu-fra-1.relay.example.org";
    private readonly ManualTimeProvider _clock = new();
    private readonly Key _serverKey = Key.Create(SignatureAlgorithm.Ed25519);
    private readonly Guid _serverId = Guid.CreateVersion7();

    /// <inheritdoc/>
    public void Dispose() => _serverKey.Dispose();

    private RelayRegistrationSigner CreateSigner(string relayId = RelayId) => new(_serverKey, _serverId, relayId, _clock);

    private RelayRegistrationVerifier CreateVerifier(string relayId = RelayId) => new(relayId, _clock);

    private ServerRegister Answer(RelayHello hello)
    {
        CreateSigner().TryAnswer(hello, out var answer, out var error, TestContext.Current.CancellationToken).Should().BeTrue(error?.Message);
        return answer!;
    }

    /// <summary>
    /// Verifies that a fresh answer verifies and yields the server's ID and public key.
    /// </summary>
    [Fact]
    public void TryVerify_FreshAnswer_ReturnsServerIdAndKey()
    {
        // Arrange
        var challenge = CreateVerifier().Begin();
        var answer = Answer(challenge.Hello);

        // Act
        var ok = challenge.TryVerify(answer, out var registration, out var error);

        // Assert
        ok.Should().BeTrue();
        error.Should().BeNull();
        registration!.ServerId.Should().Be(_serverId);
        registration.PublicKey.ToArray().Should().Equal(_serverKey.PublicKey.Export(KeyBlobFormat.RawPublicKey));
    }

    /// <summary>
    /// Verifies that the hello carries the relay's ID and a nonce of exactly 32 bytes that differs on every connection.
    /// </summary>
    [Fact]
    public void Begin_EachConnection_HasFreshNonceOfProtocolLength()
    {
        // Arrange
        var verifier = CreateVerifier();

        // Act
        var nonces = Enumerable.Range(0, 64).Select(_ => verifier.Begin().Hello).ToArray();

        // Assert
        nonces.Should().OnlyContain(hello => hello.RelayId == RelayId);
        nonces.Select(hello => hello.Nonce).Should().OnlyHaveUniqueItems();
        RelayEncoding.TryDecodeExact(nonces[0].Nonce, RelayProtocol.NonceBytes, out _).Should().BeTrue();
    }

    /// <summary>
    /// Verifies that a challenge answers once: the same valid answer a second time is refused.
    /// </summary>
    [Fact]
    public void TryVerify_SameAnswerTwice_SecondIsRefused()
    {
        // Arrange
        var challenge = CreateVerifier().Begin();
        var answer = Answer(challenge.Hello);
        challenge.TryVerify(answer, out _, out _).Should().BeTrue();

        // Act
        var ok = challenge.TryVerify(answer, out var registration, out var error);

        // Assert
        ok.Should().BeFalse();
        registration.Should().BeNull();
        error!.Code.Should().Be(RelayErrorCodes.RegistrationRefused);
    }

    /// <summary>
    /// Verifies that a failed attempt also uses the challenge up, so a second try with a correct answer is refused.
    /// </summary>
    [Fact]
    public void TryVerify_AfterFailedAttempt_ChallengeIsUsedUp()
    {
        // Arrange
        var challenge = CreateVerifier().Begin();
        var answer = Answer(challenge.Hello);
        challenge.TryVerify(answer with { Signature = Tamper(answer.Signature) }, out _, out _).Should().BeFalse();

        // Act
        var ok = challenge.TryVerify(answer, out _, out var error);

        // Assert
        ok.Should().BeFalse();
        error!.Code.Should().Be(RelayErrorCodes.RegistrationRefused);
    }

    /// <summary>
    /// Verifies that an answer made for one connection's nonce is refused on another connection of the same relay (replay).
    /// </summary>
    [Fact]
    public void TryVerify_AnswerFromOtherConnection_IsRefused()
    {
        // Arrange
        var verifier = CreateVerifier();
        var first = verifier.Begin();
        var second = verifier.Begin();
        var answerToFirst = Answer(first.Hello);

        // Act
        var ok = second.TryVerify(answerToFirst, out _, out var error);

        // Assert
        ok.Should().BeFalse();
        error!.Code.Should().Be(RelayErrorCodes.RegistrationRefused);
    }

    /// <summary>
    /// Verifies that an answer after the challenge lifetime is refused as expired, and one just inside it is accepted.
    /// </summary>
    /// <param name="elapsedMs">How long after the hello the answer arrives.</param>
    /// <param name="accepted">Whether it is accepted.</param>
    [Theory]
    [InlineData(30_000, true)]
    [InlineData(30_001, false)]
    [InlineData(600_000, false)]
    public void TryVerify_AnswerAfterDelay_ExpiresAfterLifetime(int elapsedMs, bool accepted)
    {
        // Arrange
        var challenge = CreateVerifier().Begin();
        var answer = Answer(challenge.Hello);
        _clock.Advance(TimeSpan.FromMilliseconds(elapsedMs));

        // Act
        var ok = challenge.TryVerify(answer, out _, out var error);

        // Assert
        ok.Should().Be(accepted);
        if (!accepted)
        {
            error!.Code.Should().Be(RelayErrorCodes.ChallengeExpired);
        }
    }

    /// <summary>
    /// Verifies that the relay refuses a challenge lifetime longer than the protocol allows.
    /// </summary>
    [Fact]
    public void Constructor_LifetimeOverProtocolMaximum_Throws()
    {
        // Act
        var act = () => new RelayRegistrationVerifier(RelayId, _clock, TimeSpan.FromMilliseconds(RelayProtocol.MaxChallengeLifetimeMs + 1));

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    /// <summary>
    /// Verifies that a signature made for another relay never verifies on this one, even with the same nonce.
    /// </summary>
    [Fact]
    public void TryVerify_SignedForOtherRelay_IsRefused()
    {
        // Arrange
        var challenge = CreateVerifier().Begin();
        var otherRelayHello = challenge.Hello with { RelayId = "us-bos-1.relay.example.org" };
        new RelayRegistrationSigner(_serverKey, _serverId, otherRelayHello.RelayId, _clock)
            .TryAnswer(otherRelayHello, out var answer, out _, TestContext.Current.CancellationToken).Should().BeTrue();

        // Act
        var ok = challenge.TryVerify(answer!, out _, out var error);

        // Assert
        ok.Should().BeFalse();
        error!.Code.Should().Be(RelayErrorCodes.RegistrationRefused);
    }

    /// <summary>
    /// Verifies that changing any signed field of a valid answer makes it fail: the signature, the server ID, the key, the timestamp.
    /// </summary>
    /// <param name="field">The field that is changed.</param>
    [Theory]
    [InlineData("signature")]
    [InlineData("serverId")]
    [InlineData("publicKey")]
    [InlineData("timestamp")]
    public void TryVerify_TamperedField_IsRefused(string field)
    {
        // Arrange
        var challenge = CreateVerifier().Begin();
        var answer = Answer(challenge.Hello);
        using var otherKey = Key.Create(SignatureAlgorithm.Ed25519);
        var tampered = field switch
        {
            "signature" => answer with { Signature = Tamper(answer.Signature) },
            "serverId" => answer with { ServerId = Guid.CreateVersion7().ToString("D") },
            "publicKey" => answer with { PublicKey = RelayEncoding.Encode(otherKey.PublicKey.Export(KeyBlobFormat.RawPublicKey)) },
            _ => answer with { TimestampMs = answer.TimestampMs + 1 },
        };

        // Act
        var ok = challenge.TryVerify(tampered, out _, out var error);

        // Assert
        ok.Should().BeFalse();
        error!.Code.Should().Be(RelayErrorCodes.RegistrationRefused);
    }

    /// <summary>
    /// Verifies that a server whose clock is more than five minutes off is refused with its own code.
    /// </summary>
    /// <param name="skewMs">How far the server's clock is off.</param>
    [Theory]
    [InlineData(300_001)]
    [InlineData(-300_001)]
    public void TryVerify_ServerClockSkewed_ReturnsClockSkew(long skewMs)
    {
        // Arrange
        var challenge = CreateVerifier().Begin();
        var serverClock = new ManualTimeProvider();
        serverClock.Advance(TimeSpan.FromMilliseconds(skewMs));
        new RelayRegistrationSigner(_serverKey, _serverId, RelayId, serverClock).TryAnswer(challenge.Hello, out var answer, out _, TestContext.Current.CancellationToken).Should().BeTrue();

        // Act
        var ok = challenge.TryVerify(answer!, out _, out var error);

        // Assert
        ok.Should().BeFalse();
        error!.Code.Should().Be(RelayErrorCodes.ClockSkew);
    }

    /// <summary>
    /// Verifies that fields not in their one accepted form are refused as malformed before any signature work.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <param name="value">Its received text.</param>
    [Theory]
    [InlineData("serverId", "")]
    [InlineData("serverId", "00000000-0000-0000-0000-000000000000")]
    [InlineData("serverId", "019A3B4C-5D6E-7F80-9A1B-2C3D4E5F6A7B")]
    [InlineData("serverId", "{019a3b4c-5d6e-7f80-9a1b-2c3d4e5f6a7b}")]
    [InlineData("serverId", "019a3b4c5d6e7f809a1b2c3d4e5f6a7b")]
    [InlineData("publicKey", "")]
    [InlineData("publicKey", "AAAA")]
    [InlineData("publicKey", "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("signature", "")]
    [InlineData("signature", "not base64 at all!")]
    public void TryVerify_FieldNotInCanonicalForm_ReturnsMalformed(string field, string value)
    {
        // Arrange
        var challenge = CreateVerifier().Begin();
        var answer = Answer(challenge.Hello);
        var bad = field switch
        {
            "serverId" => answer with { ServerId = value },
            "publicKey" => answer with { PublicKey = value },
            _ => answer with { Signature = value },
        };

        // Act
        var ok = challenge.TryVerify(bad, out _, out var error);

        // Assert
        ok.Should().BeFalse();
        error!.Code.Should().Be(RelayErrorCodes.Malformed);
    }

    /// <summary>
    /// Verifies that a public key that is not a valid Ed25519 point, with any signature, is refused and does not throw.
    /// </summary>
    [Fact]
    public void TryVerify_ZeroPublicKey_IsRefused()
    {
        // Arrange
        var challenge = CreateVerifier().Begin();
        var answer = Answer(challenge.Hello) with { PublicKey = RelayEncoding.Encode(new byte[32]), Signature = RelayEncoding.Encode(new byte[64]) };

        // Act
        var ok = challenge.TryVerify(answer, out _, out var error);

        // Assert
        ok.Should().BeFalse();
        error!.Code.Should().Be(RelayErrorCodes.RegistrationRefused);
    }

    private static string Tamper(string base64Url)
    {
        RelayEncoding.TryDecodeExact(base64Url, 64, out var bytes).Should().BeTrue();
        bytes![10] ^= 0x01;
        return RelayEncoding.Encode(bytes);
    }
}
