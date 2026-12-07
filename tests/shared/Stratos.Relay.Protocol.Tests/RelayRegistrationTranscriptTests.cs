// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Text;

namespace Stratos.Relay.Protocol.Tests;

/// <summary>Tests the exact layout of the signed registration transcript and the relay ID rules.</summary>
public sealed class RelayRegistrationTranscriptTests
{
    private static readonly byte[] _nonce = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();
    private static readonly byte[] _key = Enumerable.Range(101, 32).Select(value => (byte)value).ToArray();
    private static readonly Guid _serverId = Guid.Parse("019a3b4c-5d6e-7f80-9a1b-2c3d4e5f6a7b");

    /// <summary>
    /// Verifies the transcript byte for byte: each field as a 4-byte big-endian length and its bytes, label first, the
    /// server ID in RFC 9562 order, the timestamp as a big-endian 64-bit number.
    /// </summary>
    [Fact]
    public void Build_KnownFields_MatchesSpecifiedLayout()
    {
        // Arrange
        var expected = new List<byte>();
        void Field(byte[] bytes)
        {
            var length = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(length, (uint)bytes.Length);
            expected.AddRange(length);
            expected.AddRange(bytes);
        }

        Field(Encoding.ASCII.GetBytes("stratos-relay-register-v1"));
        Field(Encoding.ASCII.GetBytes("relay.example.org"));
        Field(_nonce);
        Field(Convert.FromHexString("019A3B4C5D6E7F809A1B2C3D4E5F6A7B"));
        Field(_key);
        Field(Convert.FromHexString("0000019A3B4C5D6E"));

        // Act
        var transcript = RelayRegistrationTranscript.Build("relay.example.org", _nonce, _serverId, _key, 0x0000019A3B4C5D6E);

        // Assert
        transcript.Should().Equal(expected);
    }

    /// <summary>
    /// Verifies that relay IDs that differ only where a naive concatenation would blur them give different transcripts.
    /// </summary>
    [Fact]
    public void Build_DifferentRelayIds_GiveDifferentTranscripts()
    {
        // Act
        var first = RelayRegistrationTranscript.Build("a.b", _nonce, _serverId, _key, 1);
        var second = RelayRegistrationTranscript.Build("a.bb", _nonce, _serverId, _key, 1);

        // Assert
        first.Should().NotEqual(second);
    }

    /// <summary>
    /// Verifies that a field of the wrong length is a programming error.
    /// </summary>
    [Fact]
    public void Build_WrongLengths_Throw()
    {
        // Act
        var shortNonce = () => RelayRegistrationTranscript.Build("relay.example.org", new byte[31], _serverId, _key, 1);
        var longKey = () => RelayRegistrationTranscript.Build("relay.example.org", _nonce, _serverId, new byte[33], 1);
        var badRelay = () => RelayRegistrationTranscript.Build("Relay", _nonce, _serverId, _key, 1);

        // Assert
        shortNonce.Should().Throw<ArgumentException>();
        longKey.Should().Throw<ArgumentException>();
        badRelay.Should().Throw<ArgumentException>();
    }

    /// <summary>
    /// Verifies which texts are relay IDs: lowercase DNS names only.
    /// </summary>
    /// <param name="relayId">The text.</param>
    /// <param name="valid">Whether it is a relay ID.</param>
    [Theory]
    [InlineData("eu-fra-1.relay.stratosmedia.eu", true)]
    [InlineData("localhost", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("", false)]
    [InlineData("EU-FRA-1.relay.example.org", false)]
    [InlineData("relay.example.org.", false)]
    [InlineData("-relay.example.org", false)]
    [InlineData("relay-.example.org", false)]
    [InlineData("relay..example.org", false)]
    [InlineData("relay.example.org:443", false)]
    [InlineData("rélay.example.org", false)]
    public void IsValid_Texts_AcceptsLowercaseHostNamesOnly(string relayId, bool valid)
    {
        // Act
        var ok = RelayIds.IsValid(relayId);

        // Assert
        ok.Should().Be(valid);
    }

    /// <summary>
    /// Verifies that a relay ID longer than the DNS limit or with a label longer than 63 characters is refused.
    /// </summary>
    [Fact]
    public void IsValid_TooLong_IsRefused()
    {
        // Assert
        RelayIds.IsValid(new string('a', 64) + ".example.org").Should().BeFalse();
        RelayIds.IsValid(string.Join('.', Enumerable.Repeat(new string('a', 63), 4))).Should().BeFalse();
    }
}
