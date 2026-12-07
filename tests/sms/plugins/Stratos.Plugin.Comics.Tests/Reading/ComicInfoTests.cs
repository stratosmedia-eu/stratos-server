// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using Stratos.Plugin.Comics.Model;
using Stratos.Plugin.Comics.Reading;

namespace Stratos.Plugin.Comics.Tests.Reading;

/// <summary>Unit tests for <see cref="ComicInfo"/> XML parsing and edge cases.</summary>
public sealed class ComicInfoTests
{
    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    /// <summary>Verifies that Manga=YesAndRightToLeft sets right-to-left direction and manga flag.</summary>
    [Theory]
    [InlineData("YesAndRightToLeft", true, ReadingDirection.Rtl)]
    [InlineData("Yes", true, ReadingDirection.Ltr)]
    [InlineData("No", false, ReadingDirection.Ltr)]
    [InlineData("", false, ReadingDirection.Ltr)]
    public void Parse_MangaSetting_SetsIsMangaAndDirection(string mangaValue, bool expectedIsManga, ReadingDirection expectedDirection)
    {
        // Arrange
        var xml = $"<ComicInfo><Title>Manga Test</Title><Manga>{mangaValue}</Manga></ComicInfo>";

        // Act
        var info = ComicInfo.Parse(Bytes(xml));

        // Assert
        info.IsManga.Should().Be(expectedIsManga);
        info.Direction.Should().Be(expectedDirection);
    }

    /// <summary>Verifies that missing fields default to null or standard defaults without error.</summary>
    [Fact]
    public void Parse_MissingFields_DefaultsToNullOrEmpty()
    {
        // Arrange
        const string Xml = "<ComicInfo/>";

        // Act
        var info = ComicInfo.Parse(Bytes(Xml));

        // Assert
        info.Title.Should().BeNull();
        info.Series.Should().BeNull();
        info.SeriesGroup.Should().BeNull();
        info.StoryArc.Should().BeNull();
        info.Number.Should().BeNull();
        info.Volume.Should().BeNull();
        info.Summary.Should().BeNull();
        info.Publisher.Should().BeNull();
        info.Year.Should().BeNull();
        info.Month.Should().BeNull();
        info.Day.Should().BeNull();
        info.PublishedDate.Should().BeNull();
        info.Language.Should().BeNull();
        info.IsManga.Should().BeFalse();
        info.Direction.Should().Be(ReadingDirection.Ltr);
        info.AgeRating.Should().BeNull();
        info.Credits.Should().BeEmpty();
        info.Pages.Should().BeEmpty();
    }

    /// <summary>Verifies that out-of-range or malformed numbers are parsed as null.</summary>
    [Fact]
    public void Parse_BadNumbers_TreatedAsNull()
    {
        // Arrange
        const string Xml = """
            <ComicInfo>
              <Title>Bad Numbers</Title>
              <Volume>-1</Volume>
              <Year>0</Year>
              <Month>13</Month>
              <Day>32</Day>
            </ComicInfo>
            """;

        // Act
        var info = ComicInfo.Parse(Bytes(Xml));

        // Assert
        info.Volume.Should().BeNull();
        info.Year.Should().BeNull();
        info.Month.Should().BeNull();
        info.Day.Should().BeNull();
        info.PublishedDate.Should().BeNull();
    }

    /// <summary>Verifies that non-numeric strings in numeric tags are parsed as null.</summary>
    [Theory]
    [InlineData("Year", "two thousand")]
    [InlineData("Month", "October")]
    [InlineData("Day", "first")]
    [InlineData("Volume", "abc")]
    public void Parse_NonNumericStringsInNumberTags_ReturnsNull(string tag, string value)
    {
        // Arrange
        var xml = $"<ComicInfo><Title>Test</Title><{tag}>{value}</{tag}></ComicInfo>";

        // Act
        var info = ComicInfo.Parse(Bytes(xml));

        // Assert
        switch (tag)
        {
            case "Year":
                info.Year.Should().BeNull();
                break;
            case "Month":
                info.Month.Should().BeNull();
                break;
            case "Day":
                info.Day.Should().BeNull();
                break;
            case "Volume":
                info.Volume.Should().BeNull();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(tag));
        }
    }

    /// <summary>Verifies parsing of the Pages element, duplicate image handling, and page type fallback.</summary>
    [Fact]
    public void Parse_PagesList_ExtractsPagesAndHandlesEdgeCases()
    {
        // Arrange
        const string Xml = """
            <ComicInfo>
              <Title>Pages Test</Title>
              <Pages>
                <Page Image="0" Type="FrontCover" ImageWidth="1200" ImageHeight="1600" DoublePage="false" />
                <Page Image="1" Type="Story" ImageWidth="800" ImageHeight="1200" DoublePage="true" />
                <Page Image="1" Type="BackCover" ImageWidth="999" ImageHeight="999" />
                <Page Image="-1" Type="Story" />
                <Page Image="2" Type="UnknownType" ImageWidth="-50" ImageHeight="999999" />
              </Pages>
            </ComicInfo>
            """;

        // Act
        var info = ComicInfo.Parse(Bytes(Xml));

        // Assert
        info.Pages.Should().HaveCount(3);

        // Page 0
        info.Pages[0].Type.Should().Be(PageType.FrontCover);
        info.Pages[0].Width.Should().Be(1200);
        info.Pages[0].Height.Should().Be(1600);
        info.Pages[0].IsDoublePage.Should().BeFalse();

        // Page 1: duplicate with Image="1" is skipped; first one wins
        info.Pages[1].Type.Should().Be(PageType.Story);
        info.Pages[1].Width.Should().Be(800);
        info.Pages[1].Height.Should().Be(1200);
        info.Pages[1].IsDoublePage.Should().BeTrue();

        // Page -1 is skipped (Image < 0)

        // Page 2: UnknownType defaults to Story; invalid width/height return null
        info.Pages[2].Type.Should().Be(PageType.Story);
        info.Pages[2].Width.Should().BeNull();
        info.Pages[2].Height.Should().BeNull();
    }

    /// <summary>Verifies that unknown or custom XML elements are ignored without causing errors.</summary>
    [Fact]
    public void Parse_UnknownElements_AreIgnored()
    {
        // Arrange
        const string Xml = """
            <ComicInfo>
              <Title>Known Title</Title>
              <Series>Known Series</Series>
              <CustomMetadata>Custom Value</CustomMetadata>
              <ExtraTag attr="something">
                <NestedTag>Nested</NestedTag>
              </ExtraTag>
            </ComicInfo>
            """;

        // Act
        var info = ComicInfo.Parse(Bytes(Xml));

        // Assert
        info.Title.Should().Be("Known Title");
        info.Series.Should().Be("Known Series");
    }

    /// <summary>Verifies that XML documents containing DTD or external entities (XXE) are refused and return Empty.</summary>
    [Fact]
    public void Parse_ExternalEntityOrDtd_RefusedAndReturnsEmpty()
    {
        // Arrange: XXE attempt targeting /etc/passwd
        const string Xxe = """
            <?xml version="1.0" encoding="utf-8"?>
            <!DOCTYPE ComicInfo [
              <!ENTITY xxe SYSTEM "file:///etc/passwd">
            ]>
            <ComicInfo>
              <Title>&xxe;</Title>
            </ComicInfo>
            """;

        // Act
        var info = ComicInfo.Parse(Bytes(Xxe));

        // Assert
        info.Should().Be(ComicInfo.Empty);
    }
}
