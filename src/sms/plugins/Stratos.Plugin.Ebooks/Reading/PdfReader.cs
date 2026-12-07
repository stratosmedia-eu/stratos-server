// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Xml.Linq;
using Stratos.Core.Results;
using Stratos.Plugin.Ebooks.Model;

namespace Stratos.Plugin.Ebooks.Reading;

/// <summary>
/// Reads what a PDF says about itself from its XMP metadata packet (title, authors, publisher, date, language), without a
/// PDF library: the packet is plain XML, and PDF writers keep it uncompressed so that tools like this one can find it.
/// </summary>
/// <remarks>
/// Only the start and the end of the file are searched (where writers put the packet), so a large PDF costs a few
/// megabytes of reading at most. A PDF whose metadata is only in its compressed info dictionary yields no metadata here;
/// the title then comes from the file name. A PDF library (and covers, which need a renderer) is a later step.
/// </remarks>
public static class PdfReader
{
    /// <summary>How much of the start and of the end of the file is searched for the packet, in bytes.</summary>
    public const int SearchBytes = 4 * 1024 * 1024;

    /// <summary>The largest XMP packet read, in bytes.</summary>
    public const int MaxPacketBytes = 1024 * 1024;

    private static readonly XNamespace _rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
    private static readonly XNamespace _dc = "http://purl.org/dc/elements/1.1/";
    private static readonly XNamespace _xmp = "http://ns.adobe.com/xap/1.0/";
    private static readonly XNamespace _pdf = "http://ns.adobe.com/pdf/1.3/";

    /// <summary>Reads a PDF's metadata.</summary>
    /// <param name="file">The file, readable and seekable.</param>
    /// <returns>
    /// The metadata (empty when the file has no readable packet), or <see cref="EbookErrors.Malformed"/> when the file
    /// does not start like a PDF.
    /// </returns>
    /// <exception cref="IOException">Thrown when reading the file itself fails.</exception>
    public static Result<BookMetadata> ReadMetadata(Stream file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var head = Read(file, 0, (int)Math.Min(file.Length, SearchBytes));
        if (!head.AsSpan().StartsWith("%PDF-"u8))
        {
            return EbookErrors.Malformed;
        }

        var packet = FindPacket(head);
        if (packet is null && file.Length > SearchBytes)
        {
            var tailStart = Math.Max(SearchBytes, file.Length - SearchBytes);
            packet = FindPacket(Read(file, tailStart, (int)(file.Length - tailStart)));
        }

        return packet is null || SafeXml.TryLoad(new MemoryStream(packet), MaxPacketBytes) is not { Root: { } root } ? BookMetadata.Empty : Metadata(root);
    }

    private static BookMetadata Metadata(XElement root)
    {
        var descriptions = root.Descendants(_rdf + "Description").ToArray();
        string? First(XName name) => descriptions.Select(description => description.Element(name) is { } element ? Alternative(element) ?? element.Value : description.Attribute(name)?.Value)
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

        var creators = descriptions.SelectMany(description => description.Elements(_dc + "creator"))
            .SelectMany(creator => creator.Descendants(_rdf + "li"))
            .Select(item => BookText.Clean(item.Value))
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(50)
            .Select(name => (name, (string?)null))
            .ToArray();
        return new BookMetadata
        {
            Title = BookText.Clean(First(_dc + "title")),
            Authors = creators,
            Publisher = BookText.Clean(First(_dc + "publisher")),
            PublishedDate = BookFields.Date(First(_xmp + "CreateDate") ?? First(_dc + "date")),
            Language = BookFields.Language(First(_dc + "language")),
            Description = BookFields.Description(First(_dc + "description")),
            Isbn = BookFields.Isbn(First(_dc + "identifier")),
        };

        // dc:title and dc:description are language alternatives: the default one, else the first.
        static string? Alternative(XElement element)
        {
            var items = element.Descendants(_rdf + "li").ToArray();
            return items.Length == 0 ? null
                : (items.FirstOrDefault(item => item.Attribute(XNamespace.Xml + "lang")?.Value == "x-default") ?? items[0]).Value;
        }
    }

    // The packet is "<x:xmpmeta ... </x:xmpmeta>" (inside optional <?xpacket?> markers, which are left out).
    private static byte[]? FindPacket(byte[] data)
    {
        var start = data.AsSpan().IndexOf("<x:xmpmeta"u8);
        if (start < 0)
        {
            return null;
        }

        var end = data.AsSpan(start).IndexOf("</x:xmpmeta>"u8);
        if (end < 0 || end > MaxPacketBytes)
        {
            return null;
        }

        return data.AsSpan(start, end + "</x:xmpmeta>"u8.Length).ToArray();
    }

    private static byte[] Read(Stream file, long offset, int count)
    {
        file.Seek(offset, SeekOrigin.Begin);
        var buffer = new byte[count];
        file.ReadExactly(buffer);
        return buffer;
    }
}
