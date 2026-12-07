// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using System.Text.Json;
using NSec.Cryptography;

namespace Stratos.Relay.Protocol.Tests;

/// <summary>
/// Tests that a malicious relay can at most refuse service (D-32): it learns nothing reusable, cannot make the server sign
/// anything but its own registration transcript, cannot pass a signature on to another relay, and cannot add capabilities.
/// </summary>
public sealed class HostileRelayTests : IDisposable
{
    private const string HostileRelayId = "evil.relay.example.org";
    private const string HonestRelayId = "eu-fra-1.relay.example.org";
    private readonly ManualTimeProvider _clock = new();
    private readonly Key _serverKey = Key.Create(SignatureAlgorithm.Ed25519);
    private readonly Guid _serverId = Guid.CreateVersion7();

    /// <inheritdoc/>
    public void Dispose() => _serverKey.Dispose();

    /// <summary>
    /// Verifies that a hostile relay forwarding an honest relay's hello to the server gets no signature: the server
    /// connected to the hostile relay and answers only a hello with that relay's ID (relay in the middle).
    /// </summary>
    [Fact]
    public void TryAnswer_ForwardedHelloOfOtherRelay_IsRefused()
    {
        // Arrange
        var honestChallenge = new RelayRegistrationVerifier(HonestRelayId, _clock).Begin();
        var signer = new RelayRegistrationSigner(_serverKey, _serverId, HostileRelayId, _clock);

        // Act
        var ok = signer.TryAnswer(honestChallenge.Hello, out var answer, out var error, TestContext.Current.CancellationToken);

        // Assert
        ok.Should().BeFalse();
        answer.Should().BeNull();
        error!.Code.Should().Be(RelayErrorCodes.WrongRelay);
    }

    /// <summary>
    /// Verifies that a hostile relay that copies an honest relay's nonce into its own hello gets a signature the honest
    /// relay refuses, because the transcript holds the hostile relay's ID.
    /// </summary>
    [Fact]
    public void TryVerify_SignatureObtainedByHostileRelay_IsRefusedByHonestRelay()
    {
        // Arrange
        var honestChallenge = new RelayRegistrationVerifier(HonestRelayId, _clock).Begin();
        var hostileHello = new RelayHello(HostileRelayId, honestChallenge.Hello.Nonce);
        new RelayRegistrationSigner(_serverKey, _serverId, HostileRelayId, _clock).TryAnswer(hostileHello, out var stolen, out _, TestContext.Current.CancellationToken).Should().BeTrue();

        // Act
        var ok = honestChallenge.TryVerify(stolen!, out _, out var error);

        // Assert
        ok.Should().BeFalse();
        error!.Code.Should().Be(RelayErrorCodes.RegistrationRefused);
    }

    /// <summary>
    /// Verifies that the server signs the fixed registration transcript, never the relay's bytes themselves: the signature
    /// does not verify over the raw nonce, nor over the nonce text as a JWT-style signing input.
    /// </summary>
    [Fact]
    public void TryAnswer_ChosenNonce_SignatureCoversTranscriptOnly()
    {
        // Arrange: the relay picks a nonce that is the start of a JWT signing input.
        var chosen = Encoding.ASCII.GetBytes("eyJhbGciOiJFZERTQSJ9.eyJzdWIiOiJ4In0");
        var nonce = chosen.Take(RelayProtocol.NonceBytes).ToArray();
        var hello = new RelayHello(HostileRelayId, RelayEncoding.Encode(nonce));
        var signer = new RelayRegistrationSigner(_serverKey, _serverId, HostileRelayId, _clock);

        // Act
        signer.TryAnswer(hello, out var answer, out _, TestContext.Current.CancellationToken).Should().BeTrue();

        // Assert
        RelayEncoding.TryDecodeExact(answer!.Signature, 64, out var signature).Should().BeTrue();
        var algorithm = SignatureAlgorithm.Ed25519;
        algorithm.Verify(_serverKey.PublicKey, nonce, signature!).Should().BeFalse();
        algorithm.Verify(_serverKey.PublicKey, Encoding.ASCII.GetBytes(hello.Nonce), signature!).Should().BeFalse();
        var transcript = RelayRegistrationTranscript.Build(HostileRelayId, nonce, _serverId, _serverKey.PublicKey.Export(KeyBlobFormat.RawPublicKey), answer.TimestampMs);
        algorithm.Verify(_serverKey.PublicKey, transcript, signature!).Should().BeTrue();
        transcript.AsSpan(0, 4).ToArray().Should().Equal(0, 0, 0, (byte)RelayRegistrationTranscript.DomainLabel.Length);
    }

    /// <summary>
    /// Verifies that the server's answer holds public values only: the protocol fields, the server ID, the public key,
    /// the timestamp, and the signature. No private key, no token.
    /// </summary>
    [Fact]
    public void TryAnswer_Answer_HoldsPublicFieldsOnly()
    {
        // Arrange
        var challenge = new RelayRegistrationVerifier(HostileRelayId, _clock).Begin();
        var signer = new RelayRegistrationSigner(_serverKey, _serverId, HostileRelayId, _clock);

        // Act
        signer.TryAnswer(challenge.Hello, out var answer, out _, TestContext.Current.CancellationToken).Should().BeTrue();
        var json = RelayMessageWriter.Write(answer!);

        // Assert
        using var document = JsonDocument.Parse(json);
        document.RootElement.EnumerateObject().Select(property => property.Name)
            .Should().BeEquivalentTo("v", "type", "serverId", "publicKey", "timestampMs", "signature");
        answer!.PublicKey.Should().Be(RelayEncoding.Encode(_serverKey.PublicKey.Export(KeyBlobFormat.RawPublicKey)));
    }

    /// <summary>
    /// Verifies that a hello whose nonce is not exactly 32 canonical bytes gets no signature, so the relay cannot choose
    /// how much of the transcript it controls.
    /// </summary>
    /// <param name="nonce">The nonce text the relay sends.</param>
    [Theory]
    [InlineData("")]
    [InlineData("AAAA")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAB")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAA AAAAAAAAAAAAAAAAAAAAA")]
    public void TryAnswer_NonceNotExactly32Bytes_IsRefused(string nonce)
    {
        // Arrange
        var signer = new RelayRegistrationSigner(_serverKey, _serverId, HostileRelayId, _clock);

        // Act
        var ok = signer.TryAnswer(new RelayHello(HostileRelayId, nonce), out var answer, out var error, TestContext.Current.CancellationToken);

        // Assert
        ok.Should().BeFalse();
        answer.Should().BeNull();
        error!.Code.Should().Be(RelayErrorCodes.Malformed);
    }

    /// <summary>
    /// Verifies that a relay announcing a capability the owner did not allow (a media relay) does not get it used, and
    /// that the default allowance is connection help only.
    /// </summary>
    [Fact]
    public void Select_RelayAnnouncesMediaRelay_DefaultAllowanceKeepsConnectionHelpOnly()
    {
        // Arrange
        RelayCapabilities.TryRead([RelayCapabilities.MediaRelay, RelayCapabilities.ConnectionHelp], out var announced, out _).Should().BeTrue();

        // Act
        var used = RelayCapabilities.Select(announced!, RelayCapabilities.Official);

        // Assert
        used.Should().BeEquivalentTo([RelayCapabilities.ConnectionHelp]);
    }

    /// <summary>
    /// Verifies that a relay cannot slip in a capability this protocol version does not define: it is an error, never skipped.
    /// </summary>
    /// <param name="name">The announced name.</param>
    [Theory]
    [InlineData("media-relay-v2")]
    [InlineData("Connection-Help")]
    [InlineData("")]
    [InlineData("tracking")]
    public void TryRead_UnknownCapability_ReturnsUnknownCapability(string name)
    {
        // Act
        var ok = RelayCapabilities.TryRead([RelayCapabilities.ConnectionHelp, name], out var capabilities, out var error);

        // Assert
        ok.Should().BeFalse();
        capabilities.Should().BeNull();
        error!.Code.Should().Be(RelayErrorCodes.UnknownCapability);
    }

    /// <summary>
    /// Verifies that a capability listed twice, or more capabilities than the limit, is refused.
    /// </summary>
    [Fact]
    public void TryRead_DuplicateOrTooMany_IsRefused()
    {
        // Act
        var duplicate = RelayCapabilities.TryRead([RelayCapabilities.ConnectionHelp, RelayCapabilities.ConnectionHelp], out _, out var duplicateError);
        var tooMany = RelayCapabilities.TryRead(Enumerable.Repeat(RelayCapabilities.ConnectionHelp, RelayProtocol.MaxCapabilities + 1).ToArray(), out _, out var tooManyError);

        // Assert
        duplicate.Should().BeFalse();
        duplicateError!.Code.Should().Be(RelayErrorCodes.Malformed);
        tooMany.Should().BeFalse();
        tooManyError!.Code.Should().Be(RelayErrorCodes.LimitExceeded);
    }

    /// <summary>
    /// Verifies that the signer refuses to be built for anything but an Ed25519 key and a valid relay ID.
    /// </summary>
    [Fact]
    public void Constructor_InvalidArguments_Throw()
    {
        // Arrange
        using var x25519 = Key.Create(KeyAgreementAlgorithm.X25519);

        // Act
        var wrongAlgorithm = () => new RelayRegistrationSigner(x25519, _serverId, HostileRelayId, _clock);
        var emptyId = () => new RelayRegistrationSigner(_serverKey, Guid.Empty, HostileRelayId, _clock);
        var badRelay = () => new RelayRegistrationSigner(_serverKey, _serverId, "Not A Host", _clock);

        // Assert
        wrongAlgorithm.Should().Throw<ArgumentException>();
        emptyId.Should().Throw<ArgumentException>();
        badRelay.Should().Throw<ArgumentException>();
    }
}
