// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.IO.Compression;
using System.Text;
using Stratos.Plugin.Ebooks.Reading;

namespace Stratos.Plugin.Ebooks.Tests.Reading;

/// <summary>Tests for <see cref="EpubReader"/>: EPUB 2 and 3 metadata, covers, and hostile archives (SEC-05).</summary>
public sealed class EpubReaderTests
{
    /// <summary>Verifies that an EPUB 3 package is read: refinements, authors only (not illustrators), series, ISBN, plain description.</summary>
    [Fact]
    public void ReadMetadata_Epub3_ReadsEverything()
    {
        // Act
        var metadata = EpubReader.ReadMetadata(new MemoryStream(TestBooks.Epub(TestBooks.Epub3Package)));

        // Assert
        metadata.IsSuccess.Should().BeTrue();
        var book = metadata.Value;
        book.Title.Should().Be("Čudnovate zgode šegrta Hlapića");
        book.SortTitle.Should().Be("Cudnovate zgode");
        book.Authors.Should().Equal(("Ivana Brlić-Mažuranić", "Brlić-Mažuranić, Ivana"));
        book.Publisher.Should().Be("Mladost");
        book.PublishedDate.Should().Be("1913-05-01");
        book.Year.Should().Be(1913);
        book.Language.Should().Be("hr");
        book.Isbn.Should().Be("9780306406157");
        book.Description.Should().Be("Priča o Hlapiću .");
        book.Series.Should().Be(("Hlapić", "1"));
    }

    /// <summary>Verifies that an EPUB 2 package with calibre's series tags and an ISBN-10 is read.</summary>
    [Fact]
    public void ReadMetadata_Epub2WithCalibreSeries_ReadsSeries()
    {
        // Act
        var book = EpubReader.ReadMetadata(new MemoryStream(TestBooks.Epub(TestBooks.Epub2Package, "content.opf"))).Value;

        // Assert
        book.Title.Should().Be("The Colour of Magic");
        book.Authors.Should().Equal(("Terry Pratchett", "Pratchett, Terry"));
        book.Isbn.Should().Be("0306406152");
        book.PublishedDate.Should().Be("1983");
        book.Series.Should().Be(("Discworld", "1"));
    }

    /// <summary>Verifies that the EPUB 3 cover is found relative to the package document.</summary>
    [Fact]
    public void ReadCover_Epub3_ReturnsTheImage()
    {
        // Arrange
        var file = TestBooks.Epub(TestBooks.Epub3Package, extra: new Dictionary<string, byte[]> { ["OEBPS/images/cover.png"] = TestBooks.Png });

        // Act
        var cover = EpubReader.ReadCover(new MemoryStream(file));

        // Assert
        cover.Value.Should().Equal(TestBooks.Png);
    }

    /// <summary>Verifies that a cover address that climbs out of the archive finds nothing, and a book without a cover says so.</summary>
    [Fact]
    public void ReadCover_EscapingAddressOrNoCover_ReturnsNoCover()
    {
        // Arrange: the package is at the top, so "../cover.jpg" points above the archive.
        var escaping = TestBooks.Epub(TestBooks.Epub2Package, "content.opf", new Dictionary<string, byte[]> { ["cover.jpg"] = TestBooks.Png });
        var none = TestBooks.Epub(TestBooks.Epub3Package);

        // Act
        var outside = EpubReader.ReadCover(new MemoryStream(escaping));
        var missing = EpubReader.ReadCover(new MemoryStream(none));

        // Assert
        outside.Error.Code.Should().Be("ebooks.noCover");
        missing.Error.Code.Should().Be("ebooks.noCover");
    }

    /// <summary>Verifies that broken and hostile files are refused as malformed, never with an exception.</summary>
    /// <param name="scenario">What the file is.</param>
    [Theory]
    [InlineData("notZip")]
    [InlineData("noContainer")]
    [InlineData("packageMissing")]
    [InlineData("doctype")]
    [InlineData("notAPackage")]
    [InlineData("hugePackage")]
    [InlineData("truncatedZip")]
    public void ReadMetadata_BrokenOrHostile_IsMalformed(string scenario)
    {
        // Arrange
        var file = scenario switch
        {
            "notZip" => Encoding.ASCII.GetBytes("this is not an archive"),
            "noContainer" => Zip(("mimetype", Encoding.ASCII.GetBytes("application/epub+zip"))),
            "packageMissing" => Zip(("META-INF/container.xml", Encoding.UTF8.GetBytes("<container xmlns=\"urn:oasis:names:tc:opendocument:xmlns:container\"><rootfiles><rootfile full-path=\"none.opf\"/></rootfiles></container>"))),
            "doctype" => TestBooks.Epub("<?xml version=\"1.0\"?><!DOCTYPE package [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><package xmlns=\"http://www.idpf.org/2007/opf\"><metadata>&x;</metadata></package>"),
            "notAPackage" => TestBooks.Epub("<html/>"),
            "hugePackage" => TestBooks.Epub("<package xmlns=\"http://www.idpf.org/2007/opf\"><metadata>" + new string(' ', EpubReader.MaxXmlBytes + 1) + "</metadata></package>"),
            _ => TestBooks.Epub(TestBooks.Epub3Package)[..100],
        };

        // Act
        var metadata = EpubReader.ReadMetadata(new MemoryStream(file));

        // Assert
        metadata.Error.Code.Should().Be("ebooks.malformed");
    }

    /// <summary>Verifies that an EPUB 2 cover referenced via metadata meta tag is found.</summary>
    [Fact]
    public void ReadCover_Epub2MetaCover_ReturnsTheImage()
    {
        // Arrange
        const string epub2 = """
            <?xml version="1.0" encoding="UTF-8"?>
            <package xmlns="http://www.idpf.org/2007/opf" version="2.0">
              <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
                <dc:title>Epub 2 Book</dc:title>
                <meta name="cover" content="cov"/>
              </metadata>
              <manifest>
                <item id="cov" href="images/cover.jpeg" media-type="image/jpeg"/>
              </manifest>
            </package>
            """;
        var file = TestBooks.Epub(epub2, extra: new Dictionary<string, byte[]> { ["OEBPS/images/cover.jpeg"] = TestBooks.Png });

        // Act
        var cover = EpubReader.ReadCover(new MemoryStream(file));

        // Assert
        cover.IsSuccess.Should().BeTrue();
        cover.Value.Should().Equal(TestBooks.Png);
    }

    /// <summary>Verifies that ReadCover returns malformed when the container points to a missing package file.</summary>
    [Fact]
    public void ReadCover_MissingOpf_IsMalformed()
    {
        // Arrange
        var file = Zip(
            ("mimetype", Encoding.ASCII.GetBytes("application/epub+zip")),
            ("META-INF/container.xml", Encoding.UTF8.GetBytes("<container xmlns=\"urn:oasis:names:tc:opendocument:xmlns:container\"><rootfiles><rootfile full-path=\"missing.opf\"/></rootfiles></container>")));

        // Act
        var cover = EpubReader.ReadCover(new MemoryStream(file));

        // Assert
        cover.Error.Code.Should().Be("ebooks.malformed");
    }

    /// <summary>Verifies that EPUB 3 with nav document and EPUB 2 with NCX are parsed without issues.</summary>
    [Fact]
    public void ReadMetadata_Epub3NavAndEpub2Ncx_ReadsSuccessfully()
    {
        // Arrange: EPUB 3 with nav
        const string epub3Nav = """
            <?xml version="1.0" encoding="UTF-8"?>
            <package xmlns="http://www.idpf.org/2007/opf" version="3.0">
              <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
                <dc:title>EPUB 3 Nav</dc:title>
              </metadata>
              <manifest>
                <item id="nav" href="nav.xhtml" media-type="application/xhtml+xml" properties="nav"/>
                <item id="c1" href="ch1.xhtml" media-type="application/xhtml+xml"/>
              </manifest>
              <spine>
                <itemref idref="c1"/>
              </spine>
            </package>
            """;

        // Arrange: EPUB 2 with NCX
        const string epub2Ncx = """
            <?xml version="1.0" encoding="UTF-8"?>
            <package xmlns="http://www.idpf.org/2007/opf" version="2.0">
              <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
                <dc:title>EPUB 2 NCX</dc:title>
              </metadata>
              <manifest>
                <item id="ncx" href="toc.ncx" media-type="application/x-dtbncx+xml"/>
                <item id="c1" href="ch1.xhtml" media-type="application/xhtml+xml"/>
              </manifest>
              <spine toc="ncx">
                <itemref idref="c1"/>
              </spine>
            </package>
            """;

        // Act
        var meta3 = EpubReader.ReadMetadata(new MemoryStream(TestBooks.Epub(epub3Nav)));
        var meta2 = EpubReader.ReadMetadata(new MemoryStream(TestBooks.Epub(epub2Ncx)));

        // Assert
        meta3.IsSuccess.Should().BeTrue();
        meta3.Value.Title.Should().Be("EPUB 3 Nav");
        meta2.IsSuccess.Should().BeTrue();
        meta2.Value.Title.Should().Be("EPUB 2 NCX");
    }

    /// <summary>Verifies that an EPUB specifying the cover solely via OPF guide reference yields NoCover because guide is unparsed.</summary>
    [Fact]
    public void ReadCover_GuideReferenceCoverOnly_ReturnsNoCover()
    {
        // Arrange: OPF with guide reference for cover, but no properties="cover-image" and no meta name="cover"
        const string epubGuide = """
            <?xml version="1.0" encoding="UTF-8"?>
            <package xmlns="http://www.idpf.org/2007/opf" version="2.0">
              <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
                <dc:title>Guide Cover Book</dc:title>
              </metadata>
              <manifest>
                <item id="cover-page" href="cover.xhtml" media-type="application/xhtml+xml"/>
                <item id="cov-img" href="cover.jpg" media-type="image/jpeg"/>
              </manifest>
              <guide>
                <reference type="cover" title="Cover" href="cover.jpg"/>
              </guide>
            </package>
            """;
        var file = TestBooks.Epub(epubGuide, extra: new Dictionary<string, byte[]> { ["OEBPS/cover.jpg"] = TestBooks.Png });

        // Act
        var cover = EpubReader.ReadCover(new MemoryStream(file));

        // Assert
        cover.Error.Code.Should().Be("ebooks.noCover");
    }

    /// <summary>Verifies that manifest hrefs attempting directory traversal beyond the archive root are rejected.</summary>
    /// <param name="href">The relative href attempting traversal beyond the archive root.</param>
    [Theory]
    [InlineData("../../escape.jpg")]
    [InlineData("../../../escape.jpg")]
    [InlineData("sub/../../../escape.jpg")]
    public void ReadCover_PathTraversalWithDotDot_ReturnsNoCover(string href)
    {
        // Arrange
        var pkg = $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <package xmlns="http://www.idpf.org/2007/opf" version="3.0">
              <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
                <dc:title>Traversal Book</dc:title>
              </metadata>
              <manifest>
                <item id="c" href="{href}" media-type="image/jpeg" properties="cover-image"/>
              </manifest>
            </package>
            """;
        var file = TestBooks.Epub(pkg, "OEBPS/content.opf", new Dictionary<string, byte[]> { ["escape.jpg"] = TestBooks.Png });

        // Act
        var cover = EpubReader.ReadCover(new MemoryStream(file));

        // Assert
        cover.Error.Code.Should().Be("ebooks.noCover");
    }

    /// <summary>Verifies that an entry that inflates past the limit (a zip bomb) is not read whole.</summary>
    [Fact]
    public void ReadCover_EntryLargerThanTheLimit_IsMalformed()
    {
        // Arrange: 21 MiB of zeros compress to a few kilobytes.
        var file = TestBooks.Epub(TestBooks.Epub3Package, extra: new Dictionary<string, byte[]> { ["OEBPS/images/cover.png"] = new byte[EpubReader.MaxCoverBytes + (1024 * 1024)] });

        // Act
        var cover = EpubReader.ReadCover(new MemoryStream(file));

        // Assert
        file.Length.Should().BeLessThan(1024 * 1024);
        cover.Error.Code.Should().Be("ebooks.malformed");
    }

    private static byte[] Zip(params (string Name, byte[] Bytes)[] entries)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, bytes) in entries)
            {
                using var stream = archive.CreateEntry(name).Open();
                stream.Write(bytes);
            }
        }

        return buffer.ToArray();
    }
}
