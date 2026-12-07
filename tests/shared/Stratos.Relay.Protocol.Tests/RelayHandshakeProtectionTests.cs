// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using NSec.Cryptography;

namespace Stratos.Relay.Protocol.Tests;

/// <summary>
/// Tests the handshake's abuse protection in the pure verifier and signers (SMRS-04): the proof of work the hello asks for,
/// a private relay's access proof, and the order of the checks (both before the signature).
/// </summary>
public sealed class RelayHandshakeProtectionTests : IDisposable
{
    private const string RelayId = "eu-fra-1.relay.example.org";
    private const string Secret = "a private relay's shared secret";
    private readonly ManualTimeProvider _clock = new();
    private readonly Key _key = Key.Create(SignatureAlgorithm.Ed25519);
    private readonly Guid _serverId = Guid.CreateVersion7();

    /// <inheritdoc/>
    public void Dispose() => _key.Dispose();

    private RelayRegistrationSigner Signer(RelayAccessSecret? secret = null) => new(_key, _serverId, RelayId, _clock, secret);

    private ServerRegister Answer(RelayHello hello, RelayAccessSecret? secret = null)
    {
        Signer(secret).TryAnswer(hello, out var answer, out var error, TestContext.Current.CancellationToken).Should().BeTrue(error?.Message);
        return answer!;
    }

    /// <summary>
    /// Verifies that the hello carries the asked difficulty, the signer answers with a proof that meets it, and the answer
    /// verifies.
    /// </summary>
    [Fact]
    public void TryVerify_HelloAsksForWork_SignerProvesItAndVerifies()
    {
        // Arrange
        var challenge = new RelayRegistrationVerifier(RelayId, _clock).Begin(powBits: 12);

        // Act
        var answer = Answer(challenge.Hello);
        var ok = challenge.TryVerify(answer, out _, out var error);

        // Assert
        challenge.Hello.PowBits.Should().Be(12);
        answer.Pow.Should().NotBeNull();
        ok.Should().BeTrue(error?.Message);
    }

    /// <summary>
    /// Verifies that an answer without the proof, or with a proof made for no work, is refused with <c>pow_refused</c> even
    /// when its signature is broken too: the work is checked before the signature it protects.
    /// </summary>
    [Fact]
    public void TryVerify_MissingOrWeakProof_PowRefusedBeforeSignature()
    {
        // Arrange
        var verifier = new RelayRegistrationVerifier(RelayId, _clock);
        var missing = verifier.Begin(powBits: RelayProtocol.MaxPowBits);
        var weak = verifier.Begin(powBits: RelayProtocol.MaxPowBits);
        var brokenSignature = RelayEncoding.Encode(new byte[64]);

        // Signed over a copy of the hello that asks for no work: the transcript does not hold the difficulty, so the signature stays valid.
        var missingAnswer = Answer(missing.Hello with { PowBits = 0 }) with { Signature = brokenSignature };
        var weakAnswer = Answer(weak.Hello with { PowBits = 0 }) with { Pow = RelayEncoding.Encode(new byte[RelayProtocol.PowNonceBytes]) };

        // Act
        missing.TryVerify(missingAnswer, out _, out var missingError).Should().BeFalse();
        weak.TryVerify(weakAnswer, out _, out var weakError).Should().BeFalse();

        // Assert
        missingError!.Code.Should().Be(RelayErrorCodes.PowRefused);
        weakError!.Code.Should().Be(RelayErrorCodes.PowRefused, "an all-zero answer meets 24 bits for a random nonce with odds of 1 in 16 million");
    }

    /// <summary>
    /// Verifies that a proof in the wrong form is malformed, like every other field.
    /// </summary>
    [Fact]
    public void TryVerify_ProofWrongLength_Malformed()
    {
        // Arrange
        var challenge = new RelayRegistrationVerifier(RelayId, _clock).Begin(powBits: 4);
        var answer = Answer(challenge.Hello) with { Pow = RelayEncoding.Encode(new byte[4]) };

        // Act
        challenge.TryVerify(answer, out _, out var error).Should().BeFalse();

        // Assert
        error!.Code.Should().Be(RelayErrorCodes.Malformed);
    }

    /// <summary>
    /// Verifies that a private relay refuses an answer without the access proof, or with one made from another secret, with
    /// <c>access_refused</c>, before the proof of work, and accepts the right one.
    /// </summary>
    [Fact]
    public void TryVerify_PrivateRelay_RefusesWithoutRightSecret()
    {
        // Arrange
        var verifier = new RelayRegistrationVerifier(RelayId, _clock, accessSecret: new RelayAccessSecret(Secret));
        var none = verifier.Begin(powBits: 8);
        var wrong = verifier.Begin(powBits: 8);
        var right = verifier.Begin(powBits: 8);

        // Act
        none.TryVerify(Answer(none.Hello) with { Pow = null }, out _, out var noneError).Should().BeFalse();
        wrong.TryVerify(Answer(wrong.Hello, new RelayAccessSecret(Secret + " but not quite")), out _, out var wrongError).Should().BeFalse();
        var ok = right.TryVerify(Answer(right.Hello, new RelayAccessSecret(Secret)), out _, out var rightError);

        // Assert
        verifier.IsPrivate.Should().BeTrue();
        noneError!.Code.Should().Be(RelayErrorCodes.AccessRefused, "the access check comes before the proof of work");
        wrongError!.Code.Should().Be(RelayErrorCodes.AccessRefused);
        ok.Should().BeTrue(rightError?.Message);
    }

    /// <summary>
    /// Verifies that the answer carries only a proof of the secret, never the secret itself.
    /// </summary>
    [Fact]
    public void TryAnswer_WithSecret_MessageNeverContainsSecret()
    {
        // Arrange
        var challenge = new RelayRegistrationVerifier(RelayId, _clock, accessSecret: new RelayAccessSecret(Secret)).Begin();

        // Act
        var text = Encoding.UTF8.GetString(RelayMessageWriter.Write(Answer(challenge.Hello, new RelayAccessSecret(Secret))));

        // Assert
        text.Should().Contain("\"access\":");
        text.Should().NotContain(Secret);
    }

    /// <summary>
    /// Verifies that a public relay ignores an access proof a peer sends anyway (a peer configured for a private relay).
    /// </summary>
    [Fact]
    public void TryVerify_PublicRelayWithProof_Accepted()
    {
        // Arrange
        var challenge = new RelayRegistrationVerifier(RelayId, _clock).Begin();

        // Act
        var ok = challenge.TryVerify(Answer(challenge.Hello, new RelayAccessSecret(Secret)), out _, out var error);

        // Assert
        ok.Should().BeTrue(error?.Message);
    }

    /// <summary>
    /// Verifies that the client's connect request goes through the same checks: work and access before the signature.
    /// </summary>
    [Fact]
    public void TryVerifyConnect_PrivateRelayWithWork_SameChecks()
    {
        // Arrange
        var secret = new RelayAccessSecret(Secret);
        var verifier = new RelayRegistrationVerifier(RelayId, _clock, accessSecret: secret);
        var good = verifier.Begin(powBits: 10);
        var noWork = verifier.Begin(powBits: 10);
        var signer = new RelayConnectSigner(_key, RelayId, _clock, secret);
        signer.TryAnswer(good.Hello, _serverId, out var goodAnswer, out _, TestContext.Current.CancellationToken).Should().BeTrue();
        signer.TryAnswer(noWork.Hello, _serverId, out var noWorkAnswer, out _, TestContext.Current.CancellationToken).Should().BeTrue();

        // Act
        var ok = good.TryVerifyConnect(goodAnswer!, out _, out var goodError);
        noWork.TryVerifyConnect(noWorkAnswer! with { Pow = null }, out _, out var noWorkError).Should().BeFalse();

        // Assert
        ok.Should().BeTrue(goodError?.Message);
        noWorkError!.Code.Should().Be(RelayErrorCodes.PowRefused);
    }

    /// <summary>
    /// Verifies that a hello asking for more work than the protocol allows is refused by the reader and by both signers, so a
    /// hostile relay cannot make a peer spin; and that a difficulty outside the range cannot be asked for by a verifier.
    /// </summary>
    [Fact]
    public void Hello_DifficultyAboveCap_RefusedEverywhere()
    {
        // Arrange
        var hello = new RelayRegistrationVerifier(RelayId, _clock).Begin().Hello with { PowBits = RelayProtocol.MaxPowBits + 1 };
        var bytes = RelayMessageWriter.Write(hello);
        var negative = RelayMessageWriter.Write(hello with { PowBits = -1 });

        // Act
        RelayMessageReader.TryReadHello(bytes, out _, out var readError).Should().BeFalse();
        RelayMessageReader.TryReadHello(negative, out _, out var negativeError).Should().BeFalse();
        Signer().TryAnswer(hello, out _, out var serverError, TestContext.Current.CancellationToken).Should().BeFalse();
        new RelayConnectSigner(_key, RelayId, _clock).TryAnswer(hello, _serverId, out _, out var clientError, TestContext.Current.CancellationToken).Should().BeFalse();
        var begin = () => new RelayRegistrationVerifier(RelayId, _clock).Begin(RelayProtocol.MaxPowBits + 1);

        // Assert
        readError!.Code.Should().Be(RelayErrorCodes.LimitExceeded);
        negativeError!.Code.Should().Be(RelayErrorCodes.Malformed);
        serverError!.Code.Should().Be(RelayErrorCodes.LimitExceeded);
        clientError!.Code.Should().Be(RelayErrorCodes.LimitExceeded);
        begin.Should().Throw<ArgumentOutOfRangeException>();
    }

    /// <summary>
    /// Verifies that a hello without proof of work leaves the field out on the wire, and the answer has no proof either, so
    /// version 1 messages stay as they were when the relay asks for none.
    /// </summary>
    [Fact]
    public void Write_NoWorkNoSecret_FieldsLeftOut()
    {
        // Arrange
        var challenge = new RelayRegistrationVerifier(RelayId, _clock).Begin();

        // Act
        var hello = Encoding.UTF8.GetString(RelayMessageWriter.Write(challenge.Hello));
        var answer = Encoding.UTF8.GetString(RelayMessageWriter.Write(Answer(challenge.Hello)));

        // Assert
        hello.Should().NotContain("powBits");
        answer.Should().NotContain("\"pow\"").And.NotContain("\"access\"");
    }

    /// <summary>
    /// Verifies that the new error codes are known, so a peer passes them on instead of mapping them to <c>unexpected_message</c>.
    /// </summary>
    [Fact]
    public void Normalize_NewCodes_Known()
    {
        // Act & Assert
        RelayErrorCodes.Normalize(RelayErrorCodes.AccessRefused).Should().Be(RelayErrorCodes.AccessRefused);
        RelayErrorCodes.Normalize(RelayErrorCodes.PowRefused).Should().Be(RelayErrorCodes.PowRefused);
    }
}
