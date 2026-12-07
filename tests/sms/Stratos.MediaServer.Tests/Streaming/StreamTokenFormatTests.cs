// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Text;
using Stratos.Core.Streaming;
using Stratos.MediaServer.Streaming;

namespace Stratos.MediaServer.Tests.Streaming;

/// <summary>The wire form of stream tokens: round trip, URL safety, and refusal of anything changed or signed by another key.</summary>
public sealed class StreamTokenFormatTests : IDisposable
{
    private readonly TestServerIdentity _identity = new();
    private readonly TestServerIdentity _other = new();
    private readonly StreamGrant _grant = new(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), DateTimeOffset.FromUnixTimeSeconds(1_800_000_000));

    /// <inheritdoc/>
    public void Dispose()
    {
        _identity.Dispose();
        _other.Dispose();
    }

    /// <summary>Verifies that a token reads back as what was written, and is URL-safe without escaping.</summary>
    [Fact]
    public void Read_WrittenToken_ReturnsTheGrant()
    {
        // Act
        var token = Write(_identity);
        var read = StreamTokenFormat.Read(token, Verify(_identity));

        // Assert
        read.Should().Be(_grant);
        token.Should().HaveLength(StreamTokenFormat.Length).And.MatchRegex("^[A-Za-z0-9_-]+$");
        Uri.EscapeDataString(token).Should().Be(token);
    }

    /// <summary>Verifies that a token signed by another server's key is refused.</summary>
    [Fact]
    public void Read_OtherKey_ReturnsNull()
    {
        StreamTokenFormat.Read(Write(_other), Verify(_identity)).Should().BeNull();
    }

    /// <summary>Verifies that changing any single byte of the token (payload or signature) makes it invalid.</summary>
    [Fact]
    public void Read_AnyByteChanged_ReturnsNull()
    {
        // Arrange
        var bytes = Base64Url.DecodeFromChars(Write(_identity));

        // Act / Assert
        for (var index = 0; index < bytes.Length; index++)
        {
            var changed = (byte[])bytes.Clone();
            changed[index] ^= 0x01;
            StreamTokenFormat.Read(Base64Url.EncodeToString(changed), Verify(_identity)).Should().BeNull($"byte {index} was changed");
        }
    }

    /// <summary>Verifies that malformed tokens are refused without an exception.</summary>
    /// <param name="token">The malformed token.</param>
    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("eyJhbGciOiJFZERTQSJ9.eyJzdWIiOiIxIn0.c2ln")]
    public void Read_Malformed_ReturnsNull(string token)
    {
        StreamTokenFormat.Read(token, Verify(_identity)).Should().BeNull();
    }

    /// <summary>Verifies that a token of the right length with characters outside base64url is refused.</summary>
    [Fact]
    public void Read_RightLengthNotBase64Url_ReturnsNull()
    {
        StreamTokenFormat.Read(new string('*', StreamTokenFormat.Length), Verify(_identity)).Should().BeNull();
    }

    /// <summary>Verifies that the signed message starts with the stream-token prefix, so the signature is valid for nothing else.</summary>
    [Fact]
    public void Write_ValidGrant_SignsTheDomainPrefixAndThePayload()
    {
        // Arrange
        byte[]? signed = null;

        // Act
        StreamTokenFormat.Write(_grant, data =>
        {
            signed = data;
            return _identity.Sign(data);
        });

        // Assert
        signed.Should().NotBeNull();
        signed![..StreamTokenFormat.Domain.Length].Should().Equal(StreamTokenFormat.Domain);
        signed[StreamTokenFormat.Domain.Length].Should().Be(StreamTokenFormat.Version);
    }

    /// <summary>Verifies that a token starts with version 2 and the Ed25519 algorithm byte (PQ-04).</summary>
    [Fact]
    public void Write_ValidGrant_StartsWithVersionAndAlgorithm()
    {
        // Act
        var bytes = Base64Url.DecodeFromChars(Write(_identity));

        // Assert
        bytes[..2].Should().Equal(StreamTokenFormat.Version, StreamTokenFormat.Ed25519Algorithm);
    }

    /// <summary>Verifies that a version-1 token (no algorithm byte, issued before an upgrade) is still read until it expires.</summary>
    [Fact]
    public void Read_VersionOneToken_ReturnsTheGrant()
    {
        // Arrange
        var token = Resign(_identity, Base64Url.DecodeFromChars(Write(_identity)), payload => [StreamTokenFormat.LegacyVersion, .. payload[2..]]);

        // Act
        var read = StreamTokenFormat.Read(token, Verify(_identity));

        // Assert
        token.Should().HaveLength(StreamTokenFormat.LegacyLength);
        read.Should().Be(_grant);
    }

    /// <summary>Verifies that a correctly signed token of an unknown version or algorithm is refused.</summary>
    /// <param name="version">The version byte.</param>
    /// <param name="algorithm">The algorithm byte.</param>
    [Theory]
    [InlineData(2, 2)]
    [InlineData(2, 0)]
    [InlineData(3, 1)]
    [InlineData(1, 1)]
    public void Read_UnknownVersionOrAlgorithm_ReturnsNull(byte version, byte algorithm)
    {
        // Arrange
        var token = Resign(_identity, Base64Url.DecodeFromChars(Write(_identity)), payload => [version, algorithm, .. payload[2..]]);

        // Act
        var read = StreamTokenFormat.Read(token, Verify(_identity));

        // Assert
        read.Should().BeNull();
    }

    /// <summary>Verifies that a version-1-length token whose first byte is not version 1 is refused even when signed.</summary>
    [Fact]
    public void Read_LegacyLengthWithVersionTwo_ReturnsNull()
    {
        // Arrange
        var token = Resign(_identity, Base64Url.DecodeFromChars(Write(_identity)), payload => [StreamTokenFormat.Version, .. payload[2..]]);

        // Act
        var read = StreamTokenFormat.Read(token, Verify(_identity));

        // Assert
        read.Should().BeNull();
    }

    // Replaces the payload of a written token and signs it again with the same key, as a token of another format would be.
    private static string Resign(TestServerIdentity identity, byte[] token, Func<byte[], byte[]> payload)
    {
        var changed = payload(token[..^64]);
        return Base64Url.EncodeToString([.. changed, .. identity.Sign([.. StreamTokenFormat.Domain, .. changed])]);
    }

    private string Write(TestServerIdentity identity) => StreamTokenFormat.Write(_grant, data => identity.Sign(data));

    private static Func<byte[], byte[], bool> Verify(TestServerIdentity identity) => (data, signature) => identity.Verify(data, signature);
}
