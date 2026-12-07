// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using Stratos.Plugin.Ebooks.Reading;

namespace Stratos.Plugin.Ebooks.Tests.Reading;

/// <summary>Tests for <see cref="PdfReader"/>: the XMP packet, and files that are not PDFs.</summary>
public sealed class PdfReaderTests
{
    /// <summary>Verifies that the XMP packet's default title, creators, date, and language are read.</summary>
    [Fact]
    public void ReadMetadata_XmpPacket_ReadsTitleAuthorsDateLanguage()
    {
        // Act
        var book = PdfReader.ReadMetadata(new MemoryStream(TestBooks.Pdf(TestBooks.Xmp))).Value;

        // Assert
        book.Title.Should().Be("The Bridge on the Drina");
        book.Authors.Select(author => author.Name).Should().Equal("Ivo Andrić", "Lovett F. Edwards");
        book.PublishedDate.Should().Be("1959-03-04");
        book.Language.Should().Be("en");
    }

    /// <summary>Verifies that a packet near the end of a large file is found too.</summary>
    [Fact]
    public void ReadMetadata_PacketAtTheEndOfALargeFile_IsFound()
    {
        // Act
        var book = PdfReader.ReadMetadata(new MemoryStream(TestBooks.Pdf(TestBooks.Xmp, PdfReader.SearchBytes + 1000))).Value;

        // Assert
        book.Title.Should().Be("The Bridge on the Drina");
    }

    /// <summary>Verifies that a PDF without a packet, or with a hostile one, has empty metadata, and a non-PDF is malformed.</summary>
    [Fact]
    public void ReadMetadata_NoPacketHostilePacketOrNotAPdf_DoesNotThrow()
    {
        // Act
        var none = PdfReader.ReadMetadata(new MemoryStream(TestBooks.Pdf(null)));
        var hostile = PdfReader.ReadMetadata(new MemoryStream(TestBooks.Pdf("<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><!DOCTYPE x [<!ENTITY e SYSTEM \"file:///etc/passwd\">]>&e;</x:xmpmeta>")));
        var notPdf = PdfReader.ReadMetadata(new MemoryStream(Encoding.ASCII.GetBytes("GIF89a")));

        // Assert
        none.Value.Should().Be(BookMetadata.Empty);
        hostile.Value.Should().Be(BookMetadata.Empty);
        notPdf.Error.Code.Should().Be("ebooks.malformed");
    }

    /// <summary>Verifies how dates and ISBNs are read.</summary>
    /// <param name="value">The value as written.</param>
    /// <param name="date">The expected date, or empty for none.</param>
    /// <param name="isbn">The expected ISBN, or empty for none.</param>
    [Theory]
    [InlineData("2004-05-01T00:00:00+00:00", "2004-05-01", "")]
    [InlineData("2004-13", "2004", "")]
    [InlineData("2004-02-30", "2004-02", "")]
    [InlineData("urn:isbn:978-0-306-40615-7", "", "9780306406157")]
    [InlineData("978-0-306-40615-8", "", "")]
    [InlineData("080442957X", "", "080442957X")]
    public void Fields_DatesAndIsbns_AreChecked(string value, string date, string isbn)
    {
        // Act
        var readDate = BookFields.Date(value);
        var readIsbn = BookFields.Isbn(value);

        // Assert
        if (date.Length > 0)
        {
            readDate.Should().Be(date);
        }

        readIsbn.Should().Be(isbn.Length == 0 ? null : isbn);
    }
}
