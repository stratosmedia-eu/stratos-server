// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Playback;

namespace Stratos.Core.Database.Tests;

/// <summary>Checks the text that both database providers store for the schema's closed enums.</summary>
public sealed class EnumTextTests
{
    /// <summary>Verifies the stored form of members, including the ones with digits and two words, as the migrations' checks list them.</summary>
    /// <param name="hdr">The HDR format.</param>
    /// <param name="expected">The text the <c>media_streams_hdr_known</c> check allows.</param>
    [Theory]
    [InlineData(HdrFormat.Sdr, "sdr")]
    [InlineData(HdrFormat.Hdr10, "hdr10")]
    [InlineData(HdrFormat.Hdr10Plus, "hdr10Plus")]
    [InlineData(HdrFormat.Hlg, "hlg")]
    [InlineData(HdrFormat.DolbyVision, "dolbyVision")]
    public void ToText_HdrFormat_ReturnsCamelCaseMemberName(HdrFormat hdr, string expected)
    {
        // Act
        var text = EnumText.ToText(hdr);

        // Assert
        text.Should().Be(expected);
        EnumText.Parse<HdrFormat>(text).Should().Be(hdr);
    }

    /// <summary>Verifies that every member of the other stored enums survives a round trip.</summary>
    [Fact]
    public void Parse_EveryStoredMember_ReturnsTheMember()
    {
        // Act and Assert
        foreach (var type in Enum.GetValues<MediaType>())
        {
            EnumText.Parse<MediaType>(EnumText.ToText(type)).Should().Be(type);
        }

        foreach (var kind in Enum.GetValues<StorageKind>())
        {
            EnumText.Parse<StorageKind>(EnumText.ToText(kind)).Should().Be(kind);
        }

        foreach (var kind in Enum.GetValues<MediaStreamKind>())
        {
            EnumText.Parse<MediaStreamKind>(EnumText.ToText(kind)).Should().Be(kind);
        }
    }

    /// <summary>Verifies that text that is not exactly a stored form is refused: another case, a number, an unknown name.</summary>
    /// <param name="text">The text read from a column.</param>
    [Theory]
    [InlineData("Video")]
    [InlineData("1")]
    [InlineData("")]
    [InlineData("film")]
    public void Parse_TextThatIsNotAStoredForm_ThrowsInvalidData(string text)
    {
        // Act
        var parse = () => EnumText.Parse<MediaType>(text);

        // Assert
        parse.Should().Throw<InvalidDataException>();
    }
}
