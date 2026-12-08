// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Setup;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Setup;

/// <summary>Tests the QR code drawn with block characters for the log (AUTH-08.3).</summary>
public sealed class SetupQrCodeTests
{
    /// <summary>Verifies that the drawing of a setup link decodes back to exactly that link.</summary>
    /// <param name="address">A server address of each kind.</param>
    [Theory]
    [InlineData("https://media.example.org")]
    [InlineData("http://192.168.1.20:8790")]
    [InlineData("http://[fd00:1234:5678::20]:8790")]
    [InlineData("https://a-rather-long-host-name.home.example.org/stratos")]
    public void Render_SetupLink_DecodesToTheLink(string address)
    {
        // Arrange
        var link = SetupLink.Create(address, Guid.CreateVersion7(), "11qYAYKxCrfVS_7TyWQHOg7hcvPapiMlrwIaaPcHURo", "ABCDEFGHJK23").Format();

        // Act
        var drawing = SetupQrCode.Render(link);

        // Assert
        BlockQrDecoder.Decode(drawing).Should().Be(link);
    }

    /// <summary>Verifies the generated test pattern that failed to decode on the public CI runner.</summary>
    [Fact]
    public void Render_CiFixture_DecodesToTheSetupLink()
    {
        var link = SetupLink.Create(
            "http://192.168.1.20:8790",
            Guid.Parse("01a250db-c55c-79de-9419-adf1b85cdeab"),
            "PrYDmV7JihUjfr2ywkqQ_gwm4s-_teES0O0TKNOBiD8",
            "WR8UAVDLC8FN").Format();

        BlockQrDecoder.Decode(SetupQrCode.Render(link)).Should().Be(link);
    }

    /// <summary>Verifies that fifty setup links with random server IDs and codes all decode, so no data pattern defeats the drawing.</summary>
    [Fact]
    public void Render_ManyRandomLinks_AllDecode()
    {
        // Arrange
        var links = Enumerable.Range(0, 50)
            .Select(_ => SetupLink.Create(
                "http://192.168.1.20:8790",
                Guid.CreateVersion7(),
                Base64UrlKey(),
                System.Security.Cryptography.RandomNumberGenerator.GetString(SetupLink.CodeAlphabet, SetupLink.CodeLength)).Format())
            .ToArray();

        // Act
        var decoded = links.Select(link => BlockQrDecoder.Decode(SetupQrCode.Render(link))).ToArray();

        // Assert
        decoded.Should().Equal(links);
    }

    /// <summary>Verifies that the drawing is a rectangle of block characters only, with a light border all round.</summary>
    [Fact]
    public void Render_AnyText_IsARectangleOfBlocksWithALightBorder()
    {
        // Act
        var lines = SetupQrCode.Render("https://media.example.org/setup#v=1").Split(Environment.NewLine);

        // Assert
        lines.Select(line => line.Length).Distinct().Should().ContainSingle();
        string.Concat(lines).Should().MatchRegex("^[█▀▄ ]+$");
        lines[0].Should().MatchRegex("^█+$");
        lines.Should().AllSatisfy(line => line.Should().MatchRegex("^[█▀].*[█▀]$"));
    }

    private static string Base64UrlKey() =>
        System.Buffers.Text.Base64Url.EncodeToString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
}
