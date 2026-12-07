// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;

namespace Stratos.Relay.Protocol.Tests;

/// <summary>Tests the first check every relay message goes through.</summary>
public sealed class RelayMessageParserTests
{
    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    /// <summary>
    /// Verifies that a well-formed message yields its version and type, and that fields this version does not know are ignored.
    /// </summary>
    [Fact]
    public void TryParse_ValidMessage_ReturnsEnvelope()
    {
        // Arrange
        var message = Utf8("""{"v":1,"type":"hello.v1","later":{"x":1}}""");

        // Act
        var ok = RelayMessageParser.TryParse(message, out var envelope, out var error);

        // Assert
        ok.Should().BeTrue();
        error.Should().BeNull();
        envelope.Should().Be(new RelayEnvelope(1, "hello.v1"));
    }

    /// <summary>
    /// Verifies that a message over the size cap is refused as too large, without being parsed.
    /// </summary>
    [Fact]
    public void TryParse_OverSizeCap_ReturnsTooLarge()
    {
        // Arrange
        var message = new byte[RelayProtocol.MaxMessageBytes + 1];

        // Act
        var ok = RelayMessageParser.TryParse(message, out var envelope, out var error);

        // Assert
        ok.Should().BeFalse();
        envelope.Should().BeNull();
        error!.Code.Should().Be(RelayErrorCodes.TooLarge);
    }

    /// <summary>
    /// Verifies that a message of exactly the cap is still accepted.
    /// </summary>
    [Fact]
    public void TryParse_ExactlyAtSizeCap_IsAccepted()
    {
        // Arrange
        var json = """{"v":1,"type":"ping","pad":""" + "\"" + new string('a', RelayProtocol.MaxMessageBytes - 32) + "\"}";
        var message = Utf8(json.PadRight(RelayProtocol.MaxMessageBytes));

        // Act
        var ok = RelayMessageParser.TryParse(message, out _, out _);

        // Assert
        message.Length.Should().Be(RelayProtocol.MaxMessageBytes);
        ok.Should().BeTrue();
    }

    /// <summary>
    /// Verifies that input that is not a relay message at all is refused as malformed.
    /// </summary>
    /// <param name="text">The received text.</param>
    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"v":1}""")]
    [InlineData("""{"type":"ping"}""")]
    [InlineData("""{"v":"1","type":"ping"}""")]
    [InlineData("""{"v":1,"type":5}""")]
    [InlineData("""{"v":1,"type":null}""")]
    [InlineData("""{"v":1,"type":""}""")]
    [InlineData("""{"v":1,"type":"Ping"}""")]
    [InlineData("""{"v":1,"type":"has space"}""")]
    [InlineData("""{"v":1,"type":"ping"} trailing""")]
    [InlineData("""{"v":1,"type":"ping""")]
    public void TryParse_NotARelayMessage_ReturnsMalformed(string text)
    {
        // Arrange
        var message = Utf8(text);

        // Act
        var ok = RelayMessageParser.TryParse(message, out _, out var error);

        // Assert
        ok.Should().BeFalse();
        error!.Code.Should().Be(RelayErrorCodes.Malformed);
    }

    /// <summary>
    /// Verifies that a type longer than the limit is refused as malformed.
    /// </summary>
    [Fact]
    public void TryParse_TypeTooLong_ReturnsMalformed()
    {
        // Arrange
        var message = Utf8("{\"v\":1,\"type\":\"" + new string('a', RelayProtocol.MaxTypeLength + 1) + "\"}");

        // Act
        var ok = RelayMessageParser.TryParse(message, out _, out var error);

        // Assert
        ok.Should().BeFalse();
        error!.Code.Should().Be(RelayErrorCodes.Malformed);
    }

    /// <summary>
    /// Verifies that another protocol version is refused with its own code, so a peer can tell it from garbage.
    /// </summary>
    /// <param name="version">The version number in the message.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(-1)]
    public void TryParse_OtherVersion_ReturnsUnsupportedVersion(int version)
    {
        // Arrange
        var message = Utf8($$"""{"v":{{version}},"type":"ping"}""");

        // Act
        var ok = RelayMessageParser.TryParse(message, out _, out var error);

        // Assert
        ok.Should().BeFalse();
        error!.Code.Should().Be(RelayErrorCodes.UnsupportedVersion);
    }

    /// <summary>
    /// Verifies that random bytes never make the parser throw (a parser fuzz check, SMRS protocol acceptance).
    /// </summary>
    [Fact]
    public void TryParse_RandomBytes_NeverThrows()
    {
        // Arrange
        var random = new Random(42);
        var buffer = new byte[300];

        // Act
        for (var round = 0; round < 2000; round++)
        {
            random.NextBytes(buffer);
            var ok = RelayMessageParser.TryParse(buffer.AsSpan(0, random.Next(buffer.Length)), out _, out var error);

            // Assert
            ok.Should().BeFalse();
            error.Should().NotBeNull();
        }
    }
}
