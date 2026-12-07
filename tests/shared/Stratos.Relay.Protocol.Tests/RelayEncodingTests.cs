// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol.Tests;

/// <summary>Tests the strict base64url decoding of the protocol's binary fields.</summary>
public sealed class RelayEncodingTests
{
    /// <summary>
    /// Verifies that bytes encoded and decoded come back equal for every length the protocol uses.
    /// </summary>
    /// <param name="length">The number of bytes.</param>
    [Theory]
    [InlineData(32)]
    [InlineData(64)]
    public void TryDecodeExact_EncodedBytes_RoundTrip(int length)
    {
        // Arrange
        var bytes = Enumerable.Range(0, length).Select(value => (byte)(value * 7)).ToArray();

        // Act
        var ok = RelayEncoding.TryDecodeExact(RelayEncoding.Encode(bytes), length, out var decoded);

        // Assert
        ok.Should().BeTrue();
        decoded.Should().Equal(bytes);
    }

    /// <summary>
    /// Verifies that random text never makes the decoder throw (the Try overload of the framework throws on bad input).
    /// </summary>
    [Fact]
    public void TryDecodeExact_RandomText_NeverThrows()
    {
        // Arrange
        var random = new Random(7);
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_+/= \t\n!é";

        // Act
        var act = () =>
        {
            for (var round = 0; round < 5000; round++)
            {
                var text = new string(Enumerable.Range(0, random.Next(40, 90)).Select(_ => alphabet[random.Next(alphabet.Length)]).ToArray());
                RelayEncoding.TryDecodeExact(text, 32, out _);
                RelayEncoding.TryDecodeExact(text[..Math.Min(43, text.Length)], 32, out _);
                RelayEncoding.TryDecodeExact(text[..Math.Min(86, text.Length)], 64, out _);
            }
        };

        // Assert
        act.Should().NotThrow();
    }

    /// <summary>
    /// Verifies that only the canonical spelling is accepted: no padding, no standard-base64 characters, no stray bits, no space.
    /// </summary>
    /// <param name="text">The received text for a 32-byte field.</param>
    [Theory]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAB")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA+")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA/")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAA AAAAAAAAAAAAAAAAAAAAA")]
    public void TryDecodeExact_NonCanonical_IsRefused(string text)
    {
        // Act
        var ok = RelayEncoding.TryDecodeExact(text, 32, out var bytes);

        // Assert
        ok.Should().BeFalse();
        bytes.Should().BeNull();
    }
}
