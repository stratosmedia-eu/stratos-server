// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using Stratos.Core.Auth.SecondFactors;

namespace Stratos.Core.Tests.Auth.SecondFactors;

/// <summary>Tests the TOTP algorithm (2FA-01): the RFC 6238 vectors, the ±1 step window, and the replay guard.</summary>
public sealed class TotpTests
{
    // RFC 6238 Appendix B: the SHA-1 secret is the ASCII text "12345678901234567890".
    private static readonly byte[] _rfcSecret = Encoding.ASCII.GetBytes("12345678901234567890");

    private static readonly DateTimeOffset _now = DateTimeOffset.FromUnixTimeSeconds(1_111_111_109);

    /// <summary>Verifies the SHA-1 test vectors of RFC 6238 Appendix B (8 digits, as the RFC lists them).</summary>
    /// <param name="unixSeconds">The time of the vector.</param>
    /// <param name="expected">The code the RFC gives.</param>
    [Theory]
    [InlineData(59L, "94287082")]
    [InlineData(1_111_111_109L, "07081804")]
    [InlineData(1_111_111_111L, "14050471")]
    [InlineData(1_234_567_890L, "89005924")]
    [InlineData(2_000_000_000L, "69279037")]
    [InlineData(20_000_000_000L, "65353130")]
    public void Code_Rfc6238Vectors_Match(long unixSeconds, string expected)
    {
        // Act
        var code = Totp.Code(_rfcSecret, Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(unixSeconds)), digits: 8);

        // Assert
        code.Should().Be(expected);
    }

    /// <summary>Verifies that the six-digit code is the last six digits of the eight-digit one (dynamic truncation modulo 10^6).</summary>
    [Fact]
    public void Code_SixDigits_IsTheTailOfTheRfcCode()
    {
        // Act
        var code = Totp.Code(_rfcSecret, Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(59)));

        // Assert
        code.Should().Be("287082");
    }

    /// <summary>Verifies the window: the current step and one either side match, two steps away does not.</summary>
    /// <param name="offset">Steps between the code and now.</param>
    /// <param name="matches">Whether the code is accepted.</param>
    [Theory]
    [InlineData(0, true)]
    [InlineData(-1, true)]
    [InlineData(1, true)]
    [InlineData(-2, false)]
    [InlineData(2, false)]
    public void Match_StepOffset_OnlyWithinOneStep(int offset, bool matches)
    {
        // Arrange
        var step = Totp.StepAt(_now) + offset;

        // Act
        var found = Totp.Match(_rfcSecret, Totp.Code(_rfcSecret, step), _now, null);

        // Assert
        found.Should().Be(matches ? step : null);
    }

    /// <summary>Verifies the replay guard: a code of the last used step, or an earlier one, is refused.</summary>
    [Fact]
    public void Match_StepAlreadyUsed_IsRefused()
    {
        // Arrange
        var step = Totp.StepAt(_now);
        var code = Totp.Code(_rfcSecret, step);

        // Act and assert
        Totp.Match(_rfcSecret, code, _now, step).Should().BeNull();
        Totp.Match(_rfcSecret, Totp.Code(_rfcSecret, step - 1), _now, step).Should().BeNull();
        Totp.Match(_rfcSecret, code, _now, step - 1).Should().Be(step);
    }

    /// <summary>Verifies that anything but six ASCII digits is refused without an exception.</summary>
    /// <param name="code">The malformed code.</param>
    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12 456")]
    [InlineData("١٢٣٤٥٦")]
    public void Match_Malformed_IsRefused(string code)
    {
        Totp.Match(_rfcSecret, code, _now, null).Should().BeNull();
    }

    /// <summary>Verifies the RFC 4648 Base32 test vectors (without padding) and that a new secret is 160 bits.</summary>
    [Fact]
    public void Base32AndNewSecret_Rfc4648Vectors_Match()
    {
        Base32.Encode("f"u8).Should().Be("MY");
        Base32.Encode("foob"u8).Should().Be("MZXW6YQ");
        Base32.Encode("foobar"u8).Should().Be("MZXW6YTBOI");
        Base32.Encode(_rfcSecret).Should().Be("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ");
        Totp.NewSecret().Should().HaveCount(20);
    }
}
