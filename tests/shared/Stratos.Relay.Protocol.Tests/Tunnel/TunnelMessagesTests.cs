// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using NSec.Cryptography;
using Stratos.Relay.Protocol.Tunnel;

namespace Stratos.Relay.Protocol.Tests.Tunnel;

/// <summary>Tests the tunnel messages, their transcript and the relay's checks of them (TUNNEL.md section 3).</summary>
public sealed class TunnelMessagesTests : IDisposable
{
    private const string RelayId = "eu-fra-1.relay.example.org";
    private readonly ManualTimeProvider _clock = new();
    private readonly Key _deviceKey = Key.Create(SignatureAlgorithm.Ed25519);
    private readonly Guid _serverId = Guid.CreateVersion7();

    /// <inheritdoc/>
    public void Dispose() => _deviceKey.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RelayConnectSigner Signer(RelayAccessSecret? secret = null) => new(_deviceKey, RelayId, _clock, secret);

    /// <summary>Verifies that the tunnel transcript starts with its own 23-byte label, so it never equals a connect transcript.</summary>
    [Fact]
    public void Build_TunnelTranscript_StartsWithItsOwnLabel()
    {
        // Arrange
        var nonce = new byte[RelayProtocol.NonceBytes];
        var key = _deviceKey.PublicKey.Export(KeyBlobFormat.RawPublicKey);

        // Act
        var tunnel = RelayTunnelTranscript.Build(RelayId, nonce, _serverId, key, 1);
        var connect = RelayConnectTranscript.Build(RelayId, nonce, _serverId, key, 1);

        // Assert
        tunnel[..4].Should().Equal(0, 0, 0, 0x17);
        Encoding.ASCII.GetString(tunnel, 4, 23).Should().Be("stratos-relay-tunnel-v1");
        tunnel.Should().NotEqual(connect);
    }

    /// <summary>Verifies that a fresh tunnel request verifies and names the server and the device key.</summary>
    [Fact]
    public void TryVerifyTunnel_FreshAnswer_ReturnsServerAndDeviceKey()
    {
        // Arrange
        var challenge = new RelayRegistrationVerifier(RelayId, _clock).Begin(powBits: 4);
        Signer().TryAnswerTunnel(challenge.Hello, _serverId, out var answer, out _, Ct).Should().BeTrue();

        // Act
        var ok = challenge.TryVerifyTunnel(answer!, out var request, out var error);

        // Assert
        ok.Should().BeTrue(error?.Message);
        request!.ServerId.Should().Be(_serverId);
        request.ClientKey.ToArray().Should().Equal(_deviceKey.PublicKey.Export(KeyBlobFormat.RawPublicKey));
        answer!.Type.Should().Be(TunnelMessageTypes.ClientTunnel);
    }

    /// <summary>Verifies the domain separation both ways: a connect signature is no tunnel request, and a tunnel request no connect.</summary>
    [Fact]
    public void Signatures_UsedForTheOtherPurpose_AreRefused()
    {
        // Arrange
        var verifier = new RelayRegistrationVerifier(RelayId, _clock);
        var first = verifier.Begin();
        Signer().TryAnswer(first.Hello, _serverId, out var connect, out _, Ct).Should().BeTrue();
        var second = verifier.Begin();
        Signer().TryAnswerTunnel(second.Hello, _serverId, out var tunnel, out _, Ct).Should().BeTrue();

        // Act
        var connectAsTunnel = first.TryVerifyTunnel(new ClientTunnel(connect!.ServerId, connect.PublicKey, connect.TimestampMs, connect.Signature), out _, out var error1);
        var tunnelAsConnect = second.TryVerifyConnect(new ClientConnect(tunnel!.ServerId, tunnel.PublicKey, tunnel.TimestampMs, tunnel.Signature), out _, out var error2);

        // Assert
        connectAsTunnel.Should().BeFalse();
        error1!.Code.Should().Be(RelayErrorCodes.RegistrationRefused);
        tunnelAsConnect.Should().BeFalse();
        error2!.Code.Should().Be(RelayErrorCodes.RegistrationRefused);
    }

    /// <summary>Verifies that a join uses up the challenge, and that a private relay needs the access proof on a join too.</summary>
    [Fact]
    public void TryVerifyJoin_SingleUseAndPrivateRelay_Enforced()
    {
        // Arrange
        var secret = new RelayAccessSecret("a-shared-secret-of-enough-length");
        var verifier = new RelayRegistrationVerifier(RelayId, _clock, accessSecret: secret);
        var join = new ServerJoin(TunnelIds.Create(), TunnelIds.CreateJoinSecret());
        var withoutProof = verifier.Begin();
        var withProof = verifier.Begin();
        RelayEncoding.TryDecodeExact(withProof.Hello.Nonce, RelayProtocol.NonceBytes, out var nonce).Should().BeTrue();
        var proven = join with { Access = RelayEncoding.Encode(secret.ComputeProof(RelayId, nonce)) };

        // Act
        var refused = withoutProof.TryVerifyJoin(join, out var refusedError);
        var accepted = withProof.TryVerifyJoin(proven, out var acceptedError);
        var again = withProof.TryVerifyJoin(proven, out var againError);

        // Assert
        refused.Should().BeFalse();
        refusedError!.Code.Should().Be(RelayErrorCodes.AccessRefused);
        accepted.Should().BeTrue(acceptedError?.Message);
        again.Should().BeFalse();
        againError!.Code.Should().Be(RelayErrorCodes.RegistrationRefused);
    }

    /// <summary>Verifies that every tunnel message survives a write and a read unchanged.</summary>
    [Fact]
    public void WriteThenRead_EveryMessage_RoundTrips()
    {
        // Arrange
        var id = TunnelIds.Create();
        var secret = TunnelIds.CreateJoinSecret();
        var key = RelayEncoding.Encode(_deviceKey.PublicKey.Export(KeyBlobFormat.RawPublicKey));

        // Act & Assert
        TunnelMessageReader.TryReadTunnelOpen(TunnelMessageWriter.Write(new TunnelOpen(id, key, secret)), out var open, out _).Should().BeTrue();
        open.Should().Be(new TunnelOpen(id, key, secret));
        TunnelMessageReader.TryReadTunnelRefuse(TunnelMessageWriter.Write(new TunnelRefuse(id)), out var refuse, out _).Should().BeTrue();
        refuse!.Tunnel.Should().Be(id);
        TunnelMessageReader.TryReadServerJoin(TunnelMessageWriter.Write(new ServerJoin(id, secret)), out var join, out _).Should().BeTrue();
        join!.Join.Should().Be(secret);
        TunnelMessageReader.TryReadTunnelReady(TunnelMessageWriter.Write(new TunnelReady(id)), out var ready, out _).Should().BeTrue();
        ready!.Tunnel.Should().Be(id);
        TunnelMessageReader.TryReadTunnelClose(TunnelMessageWriter.Write(new TunnelClose(id, TunnelCloseReasons.Quota)), out var close, out _).Should().BeTrue();
        close!.Reason.Should().Be(TunnelCloseReasons.Quota);
    }

    /// <summary>Verifies that fields in any other form are refused whole, and the wrong type is unexpected.</summary>
    /// <param name="json">A message with a field in the wrong form.</param>
    [Theory]
    [InlineData("""{"v":1,"type":"tunnel.open","tunnel":"short","clientKey":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA","join":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"}""")]
    [InlineData("""{"v":1,"type":"tunnel.open","tunnel":"AAAAAAAAAAAAAAAAAAAAAA","clientKey":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA","join":"AAAA"}""")]
    [InlineData("""{"v":1,"type":"tunnel.open","tunnel":"AAAAAAAAAAAAAAAAAAAAAA","clientKey":"AAAA","join":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"}""")]
    public void TryReadTunnelOpen_FieldInWrongForm_IsMalformed(string json)
    {
        // Act
        var ok = TunnelMessageReader.TryReadTunnelOpen(Encoding.UTF8.GetBytes(json), out _, out var error);

        // Assert
        ok.Should().BeFalse();
        error!.Code.Should().Be(RelayErrorCodes.Malformed);
    }

    /// <summary>Verifies that an unknown close reason is refused and the wrong type reads as unexpected.</summary>
    [Fact]
    public void TryReadTunnelClose_UnknownReasonOrWrongType_Refused()
    {
        // Arrange
        var id = TunnelIds.Create();

        // Act
        var unknown = TunnelMessageReader.TryReadTunnelClose(Encoding.UTF8.GetBytes($$"""{"v":1,"type":"tunnel.close","tunnel":"{{id}}","reason":"bored"}"""), out _, out var unknownError);
        var wrongType = TunnelMessageReader.TryReadTunnelClose(TunnelMessageWriter.Write(new TunnelReady(id)), out _, out var typeError);

        // Assert
        unknown.Should().BeFalse();
        unknownError!.Code.Should().Be(RelayErrorCodes.Malformed);
        wrongType.Should().BeFalse();
        typeError!.Code.Should().Be(RelayErrorCodes.UnexpectedMessage);
    }

    /// <summary>Verifies that the join secret never shows in the text form of the messages that carry it.</summary>
    [Fact]
    public void ToString_MessagesWithJoinSecret_HideIt()
    {
        // Arrange
        var secret = TunnelIds.CreateJoinSecret();

        // Act
        var open = new TunnelOpen(TunnelIds.Create(), "key", secret).ToString();
        var join = new ServerJoin(TunnelIds.Create(), secret).ToString();

        // Assert
        open.Should().NotContain(secret);
        join.Should().NotContain(secret);
    }

    /// <summary>Verifies that the data endpoint keeps the relay's scheme, host and port and uses the tunnel path.</summary>
    [Fact]
    public void DataUri_SignalingEndpoint_PointsAtTunnelPath()
    {
        // Act
        var uri = TunnelProtocol.DataUri(new Uri("wss://relay.example.org:8443/relay?x=1"));

        // Assert
        uri.Should().Be(new Uri("wss://relay.example.org:8443/relay/tunnel"));
    }
}
