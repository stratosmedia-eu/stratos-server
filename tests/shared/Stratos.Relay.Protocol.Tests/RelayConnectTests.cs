// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSec.Cryptography;

namespace Stratos.Relay.Protocol.Tests;

/// <summary>Tests the client's connect handshake (SMRS-02.1): the client's signer against the relay's challenge.</summary>
public sealed class RelayConnectTests : IDisposable
{
    private const string RelayId = "eu-fra-1.relay.example.org";
    private readonly ManualTimeProvider _clock = new();
    private readonly Key _clientKey = Key.Create(SignatureAlgorithm.Ed25519);
    private readonly Guid _serverId = Guid.CreateVersion7();

    /// <inheritdoc/>
    public void Dispose() => _clientKey.Dispose();

    private RelayRegistrationChallenge Begin() => new RelayRegistrationVerifier(RelayId, _clock).Begin();

    private ClientConnect Answer(RelayHello hello)
    {
        new RelayConnectSigner(_clientKey, RelayId, _clock).TryAnswer(hello, _serverId, out var answer, out var error, TestContext.Current.CancellationToken).Should().BeTrue(error?.Message);
        return answer!;
    }

    /// <summary>Verifies that a fresh connect request verifies and names the server and the client's key.</summary>
    [Fact]
    public void TryVerifyConnect_FreshAnswer_ReturnsServerAndClientKey()
    {
        // Arrange
        var challenge = Begin();
        var answer = Answer(challenge.Hello);

        // Act
        var ok = challenge.TryVerifyConnect(answer, out var request, out var error);

        // Assert
        ok.Should().BeTrue(error?.Message);
        request!.ServerId.Should().Be(_serverId);
        request.ClientKey.ToArray().Should().Equal(_clientKey.PublicKey.Export(KeyBlobFormat.RawPublicKey));
    }

    /// <summary>
    /// Verifies the domain separation: a client's connect signature cannot pass as a server registration with the same
    /// fields, and a server's registration cannot pass as a connect request.
    /// </summary>
    [Fact]
    public void Signatures_UsedForTheOtherPurpose_AreRefused()
    {
        // Arrange
        var connectChallenge = Begin();
        var connect = Answer(connectChallenge.Hello);
        var asRegister = new ServerRegister(connect.ServerId, connect.PublicKey, connect.TimestampMs, connect.Signature);

        var registerChallenge = Begin();
        new RelayRegistrationSigner(_clientKey, _serverId, RelayId, _clock).TryAnswer(registerChallenge.Hello, out var register, out _, TestContext.Current.CancellationToken).Should().BeTrue();
        var asConnect = new ClientConnect(register!.ServerId, register.PublicKey, register.TimestampMs, register.Signature);

        // Act
        var registerOk = connectChallenge.TryVerify(asRegister, out _, out var registerError);
        var connectOk = registerChallenge.TryVerifyConnect(asConnect, out _, out var connectError);

        // Assert
        registerOk.Should().BeFalse();
        registerError!.Code.Should().Be(RelayErrorCodes.RegistrationRefused);
        connectOk.Should().BeFalse();
        connectError!.Code.Should().Be(RelayErrorCodes.RegistrationRefused);
    }

    /// <summary>Verifies that the challenge answers once, whichever kind of answer comes first.</summary>
    [Fact]
    public void TryVerifyConnect_AfterAnyAnswer_IsRefused()
    {
        // Arrange
        var challenge = Begin();
        var answer = Answer(challenge.Hello);
        challenge.TryVerifyConnect(answer, out _, out _).Should().BeTrue();

        // Act
        var ok = challenge.TryVerifyConnect(answer, out _, out var error);

        // Assert
        ok.Should().BeFalse();
        error!.Code.Should().Be(RelayErrorCodes.RegistrationRefused);
    }

    /// <summary>Verifies that the client signs nothing for a hello that names another relay.</summary>
    [Fact]
    public void TryAnswer_HelloFromOtherRelay_WrongRelay()
    {
        // Arrange
        var hello = new RelayRegistrationVerifier("relay.other.example.org", _clock).Begin().Hello;

        // Act
        var ok = new RelayConnectSigner(_clientKey, RelayId, _clock).TryAnswer(hello, _serverId, out var answer, out var error, TestContext.Current.CancellationToken);

        // Assert
        ok.Should().BeFalse();
        answer.Should().BeNull();
        error!.Code.Should().Be(RelayErrorCodes.WrongRelay);
    }

    /// <summary>Verifies that the connect request is bound to the server it names: another server ID does not verify.</summary>
    [Fact]
    public void TryVerifyConnect_ServerIdChanged_IsRefused()
    {
        // Arrange
        var challenge = Begin();
        var answer = Answer(challenge.Hello) with { ServerId = Guid.CreateVersion7().ToString("D") };

        // Act
        var ok = challenge.TryVerifyConnect(answer, out _, out var error);

        // Assert
        ok.Should().BeFalse();
        error!.Code.Should().Be(RelayErrorCodes.RegistrationRefused);
    }

    /// <summary>Verifies the transcript's start: the 24-byte domain label behind its 4-byte length.</summary>
    [Fact]
    public void Build_Transcript_StartsWithLengthPrefixedLabel()
    {
        // Act
        var transcript = RelayConnectTranscript.Build(RelayId, new byte[32], _serverId, new byte[32], 0);

        // Assert
        transcript[..4].Should().Equal(0, 0, 0, 24);
        System.Text.Encoding.ASCII.GetString(transcript, 4, 24).Should().Be("stratos-relay-connect-v1");
    }
}
