// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Comics.Model;
using Stratos.Plugin.Comics.Reading;

namespace Stratos.Plugin.Comics.Tests.Reading;

/// <summary>Tests for <see cref="ComicArchive"/> and <see cref="ComicInfo"/>: pages, ComicInfo, and hostile archives (SEC-05).</summary>
public sealed class ComicArchiveTests
{
    /// <summary>Verifies that pages come in natural order, ComicInfo's page facts are merged, and non-pages are left out.</summary>
    [Fact]
    public void Read_ZipWithComicInfo_ReadsPagesInNaturalOrderAndInfo()
    {
        // Arrange
        var file = TestComics.Zip(
            ("page10.jpg", TestComics.Png),
            ("page2.jpg", TestComics.Png),
            ("Page1.png", TestComics.Png),
            ("ComicInfo.xml", TestComics.Text(TestComics.MangaInfo)),
            ("__MACOSX/._page1.png", TestComics.Png),
            ("notes.txt", TestComics.Text("not a page")));

        // Act
        var read = ComicArchive.Read(new MemoryStream(file));

        // Assert
        read.IsSuccess.Should().BeTrue();
        var (pages, info) = read.Value;
        pages.Select(page => page.EntryName).Should().Equal("Page1.png", "page2.jpg", "page10.jpg");
        pages[0].Type.Should().Be(PageType.FrontCover);
        pages[0].Width.Should().Be(1200);
        pages[2].IsDoublePage.Should().BeTrue();
        pages[1].Type.Should().Be(PageType.Story);
        info.Series.Should().Be("One Piece");
        info.Title.Should().Be("Romance Dawn");
        info.Direction.Should().Be(ReadingDirection.Rtl);
        info.IsManga.Should().BeTrue();
        info.PublishedDate.Should().Be("1997-12-24");
        info.Summary.Should().Be("A boy sets sail .");
        info.Credits.Should().Equal(new ComicCredit("writer", "Eiichiro Oda"), new ComicCredit("penciller", "Eiichiro Oda"), new ComicCredit("penciller", "Assistant One"));
        info.AgeRating.Should().Be("Teen");
    }

    /// <summary>Verifies that a TAR archive (CBT) is read too: the archive is found by its content.</summary>
    [Fact]
    public void Read_Tar_ReadsPages()
    {
        // Act
        var read = ComicArchive.Read(new MemoryStream(TestComics.Tar(("002.png", TestComics.Png), ("001.png", TestComics.Png))));

        // Assert
        read.Value.Pages.Select(page => page.EntryName).Should().Equal("001.png", "002.png");
        read.Value.Info.Should().Be(ComicInfo.Empty);
    }

    /// <summary>Verifies that entries whose names climb out, are absolute, or hold control characters are never pages.</summary>
    [Fact]
    public void Read_HostileEntryNames_AreLeftOut()
    {
        // Arrange
        var file = TestComics.Zip(
            ("../../etc/evil.png", TestComics.Png),
            ("/abs.png", TestComics.Png),
            ("C:/windows.png", TestComics.Png),
            ("bell\u0007.png", TestComics.Png),
            ("ok/01.png", TestComics.Png));

        // Act
        var read = ComicArchive.Read(new MemoryStream(file));

        // Assert
        read.Value.Pages.Select(page => page.EntryName).Should().Equal("ok/01.png");
    }

    /// <summary>Verifies the archives that are refused or have nothing to read.</summary>
    /// <param name="scenario">What the file is.</param>
    /// <param name="code">The expected error code.</param>
    [Theory]
    [InlineData("notArchive", "comics.malformed")]
    [InlineData("truncated", "comics.malformed")]
    [InlineData("noImages", "comics.noPages")]
    [InlineData("tooManyEntries", "comics.malformed")]
    public void Read_BrokenOrEmpty_ReturnsError(string scenario, string code)
    {
        // Arrange
        var file = scenario switch
        {
            "notArchive" => TestComics.Text("just text, no archive"),
            "truncated" => TestComics.Zip(("01.png", TestComics.Png), ("02.png", TestComics.Png))[..60],
            "noImages" => TestComics.Zip(("ComicInfo.xml", TestComics.Text(TestComics.MangaInfo))),
            _ => TestComics.Zip([.. Enumerable.Range(0, ComicArchive.MaxEntries + 1).Select(index => ($"{index}.png", Array.Empty<byte>()))]),
        };

        // Act
        var read = ComicArchive.Read(new MemoryStream(file));

        // Assert
        read.Error.Code.Should().Be(code);
    }

    /// <summary>Verifies that a page that inflates past the limit (a zip bomb) is not read whole.</summary>
    [Fact]
    public void ReadPage_EntryLargerThanTheLimit_IsMalformed()
    {
        // Arrange: 65 MiB of zeros compress to well under a megabyte.
        var file = TestComics.Zip(("01.png", new byte[ComicArchive.MaxPageBytes + (1024 * 1024)]));

        // Act
        var page = ComicArchive.ReadPage(new MemoryStream(file), "01.png");

        // Assert
        file.Length.Should().BeLessThan(1024 * 1024);
        page.Error.Code.Should().Be("comics.malformed");
    }

    /// <summary>Verifies that a ComicInfo.xml with a DTD, or one that is not ComicInfo, reads as empty.</summary>
    /// <param name="document">The document.</param>
    [Theory]
    [InlineData("<?xml version=\"1.0\"?><!DOCTYPE c [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><ComicInfo><Title>&x;</Title></ComicInfo>")]
    [InlineData("<NotComicInfo><Title>x</Title></NotComicInfo>")]
    [InlineData("<ComicInfo><Title>unclosed")]
    public void Parse_HostileOrForeign_IsEmpty(string document)
    {
        // Act
        var info = ComicInfo.Parse(TestComics.Text(document));

        // Assert
        info.Should().Be(ComicInfo.Empty);
    }

    /// <summary>Verifies natural ordering: numbers as numbers, letters without case, leading zeros ignored.</summary>
    [Fact]
    public void NaturalOrder_Names_SortAsPeopleRead()
    {
        // Arrange
        string[] names = ["p10.jpg", "p9.jpg", "P1.jpg", "p01b.jpg", "cover.jpg", "p100.jpg", "p2.jpg"];

        // Act
        var sorted = names.Order(NaturalOrder.Instance).ToArray();

        // Assert
        sorted.Should().Equal("cover.jpg", "P1.jpg", "p01b.jpg", "p2.jpg", "p9.jpg", "p10.jpg", "p100.jpg");
    }
}
