// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.IO.Compression;
using System.Text;

namespace Stratos.Plugin.Ebooks.Tests.Reading;

/// <summary>Builds EPUB and PDF files in memory for the tests: invented books, the formats' real shapes.</summary>
internal static class TestBooks
{
    /// <summary>A tiny PNG (1×1, transparent).</summary>
    public static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=");

    /// <summary>An EPUB 3 package with refinements, a series, an ISBN, and a cover image.</summary>
    public const string Epub3Package = """
        <?xml version="1.0" encoding="UTF-8"?>
        <package xmlns="http://www.idpf.org/2007/opf" version="3.0" unique-identifier="id">
          <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
            <dc:identifier id="id">urn:isbn:978-0-306-40615-7</dc:identifier>
            <dc:title id="t">Čudnovate zgode šegrta Hlapića</dc:title>
            <meta refines="#t" property="file-as">Cudnovate zgode</meta>
            <dc:creator id="a1">Ivana Brlić-Mažuranić</dc:creator>
            <meta refines="#a1" property="file-as">Brlić-Mažuranić, Ivana</meta>
            <meta refines="#a1" property="role" scheme="marc:relators">aut</meta>
            <dc:creator id="ill">Some Illustrator</dc:creator>
            <meta refines="#ill" property="role" scheme="marc:relators">ill</meta>
            <dc:publisher>Mladost</dc:publisher>
            <dc:date>1913-05-01T00:00:00Z</dc:date>
            <dc:language>hr</dc:language>
            <dc:description>&lt;p&gt;Priča o &lt;b&gt;Hlapiću&lt;/b&gt;.&lt;/p&gt;</dc:description>
            <meta property="belongs-to-collection" id="c1">Hlapić</meta>
            <meta refines="#c1" property="group-position">1</meta>
          </metadata>
          <manifest>
            <item id="cover" href="images/cover.png" media-type="image/png" properties="cover-image"/>
            <item id="ch1" href="text/ch1.xhtml" media-type="application/xhtml+xml"/>
          </manifest>
        </package>
        """;

    /// <summary>An EPUB 2 package with calibre's series tags and an EPUB 2 cover reference.</summary>
    public const string Epub2Package = """
        <?xml version="1.0" encoding="UTF-8"?>
        <package xmlns="http://www.idpf.org/2007/opf" version="2.0">
          <metadata xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:opf="http://www.idpf.org/2007/opf">
            <dc:title>The Colour of Magic</dc:title>
            <dc:creator opf:role="aut" opf:file-as="Pratchett, Terry">Terry Pratchett</dc:creator>
            <dc:identifier opf:scheme="ISBN">0-306-40615-2</dc:identifier>
            <dc:date>1983</dc:date>
            <meta name="calibre:series" content="Discworld"/>
            <meta name="calibre:series_index" content="1.0"/>
            <meta name="cover" content="img"/>
          </metadata>
          <manifest>
            <item id="img" href="../cover.jpg" media-type="image/jpeg"/>
          </manifest>
        </package>
        """;

    /// <summary>Builds an EPUB.</summary>
    /// <param name="package">The package document.</param>
    /// <param name="packagePath">Where the package lies in the archive.</param>
    /// <param name="extra">Further entries by name.</param>
    /// <returns>The archive's bytes.</returns>
    public static byte[] Epub(string package, string packagePath = "OEBPS/content.opf", IReadOnlyDictionary<string, byte[]>? extra = null)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(archive, "mimetype", Encoding.ASCII.GetBytes("application/epub+zip"));
            Add(archive, "META-INF/container.xml", Encoding.UTF8.GetBytes($"""
                <?xml version="1.0"?>
                <container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container">
                  <rootfiles><rootfile full-path="{packagePath}" media-type="application/oebps-package+xml"/></rootfiles>
                </container>
                """));
            Add(archive, packagePath, Encoding.UTF8.GetBytes(package));
            foreach (var (name, bytes) in extra ?? new Dictionary<string, byte[]>())
            {
                Add(archive, name, bytes);
            }
        }

        return buffer.ToArray();
    }

    /// <summary>Builds a PDF-shaped file with an XMP packet.</summary>
    /// <param name="xmp">The packet, or <c>null</c> for none.</param>
    /// <param name="padding">Bytes of filler before the packet.</param>
    /// <returns>The file's bytes.</returns>
    public static byte[] Pdf(string? xmp, int padding = 0)
    {
        var text = new StringBuilder("%PDF-1.7\n%âãÏÓ\n1 0 obj\n<< /Type /Catalog >>\nendobj\n");
        text.Append('x', padding);
        if (xmp is not null)
        {
            text.Append("2 0 obj\n<< /Type /Metadata /Subtype /XML >>\nstream\n<?xpacket begin=\"\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>\n")
                .Append(xmp)
                .Append("\n<?xpacket end=\"w\"?>\nendstream\nendobj\n");
        }

        return Encoding.UTF8.GetBytes(text.Append("%%EOF\n").ToString());
    }

    /// <summary>An XMP packet with title, two creators, a date, and a language.</summary>
    public const string Xmp = """
        <x:xmpmeta xmlns:x="adobe:ns:meta/">
          <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:xmp="http://ns.adobe.com/xap/1.0/">
              <dc:title><rdf:Alt><rdf:li xml:lang="hr">Na Drini ćuprija</rdf:li><rdf:li xml:lang="x-default">The Bridge on the Drina</rdf:li></rdf:Alt></dc:title>
              <dc:creator><rdf:Seq><rdf:li>Ivo Andrić</rdf:li><rdf:li>Lovett F. Edwards</rdf:li></rdf:Seq></dc:creator>
              <dc:language><rdf:Bag><rdf:li>en</rdf:li></rdf:Bag></dc:language>
              <xmp:CreateDate>1959-03-04T10:00:00Z</xmp:CreateDate>
            </rdf:Description>
          </rdf:RDF>
        </x:xmpmeta>
        """;

    private static void Add(ZipArchive archive, string name, byte[] bytes)
    {
        using var stream = archive.CreateEntry(name).Open();
        stream.Write(bytes);
    }
}
