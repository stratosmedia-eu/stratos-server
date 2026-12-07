// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.IO.Compression;
using System.Xml.Linq;
using Stratos.Core.Results;
using Stratos.Plugin.Ebooks.Model;

namespace Stratos.Plugin.Ebooks.Reading;

/// <summary>
/// Reads an EPUB (2 or 3): the package document (OPF) that <c>META-INF/container.xml</c> points to, for the metadata, and
/// the cover image the manifest names. Nothing is extracted to disk.
/// </summary>
/// <remarks>
/// Hardened against hostile files (SEC-05): an archive with too many entries is refused; an entry is read only up to a
/// limit, counted on the bytes actually inflated (a zip bomb lies about its size); XML has no DTD and a size limit; a
/// manifest address is resolved inside the archive's own names only, so <c>../</c> cannot leave it.
/// </remarks>
public static class EpubReader
{
    /// <summary>The most entries an EPUB may have.</summary>
    public const int MaxEntries = 10_000;

    /// <summary>The largest XML document read (container, package), in bytes once inflated.</summary>
    public const int MaxXmlBytes = 2 * 1024 * 1024;

    /// <summary>The largest cover image read, in bytes once inflated.</summary>
    public const int MaxCoverBytes = 20 * 1024 * 1024;

    private static readonly XNamespace _container = "urn:oasis:names:tc:opendocument:xmlns:container";
    private static readonly XNamespace _opf = "http://www.idpf.org/2007/opf";
    private static readonly XNamespace _dc = "http://purl.org/dc/elements/1.1/";

    /// <summary>Reads an EPUB's metadata.</summary>
    /// <param name="file">The file, readable and seekable.</param>
    /// <returns>The metadata, or <see cref="EbookErrors.Malformed"/> when the file is not a readable EPUB.</returns>
    /// <exception cref="IOException">Thrown when reading the file itself fails (the share went away).</exception>
    public static Result<BookMetadata> ReadMetadata(Stream file)
    {
        var package = OpenPackage(file, out var archive, out _);
        using (archive)
        {
            return package is null ? EbookErrors.Malformed : Metadata(package);
        }
    }

    /// <summary>Reads an EPUB's cover image.</summary>
    /// <param name="file">The file, readable and seekable.</param>
    /// <returns>The image's bytes, <see cref="EbookErrors.NoCover"/>, or <see cref="EbookErrors.Malformed"/>.</returns>
    /// <exception cref="IOException">Thrown when reading the file itself fails.</exception>
    public static Result<byte[]> ReadCover(Stream file)
    {
        var package = OpenPackage(file, out var archive, out var packagePath);
        using (archive)
        {
            if (package is null || archive is null)
            {
                return EbookErrors.Malformed;
            }

            if (CoverHref(package) is not { } href || Resolve(archive, packagePath, href) is not { } entry)
            {
                return EbookErrors.NoCover;
            }

            return ReadEntry(entry, MaxCoverBytes) is { } bytes ? bytes : EbookErrors.Malformed;
        }
    }

    private static XElement? OpenPackage(Stream file, out ZipArchive? archive, out string packagePath)
    {
        ArgumentNullException.ThrowIfNull(file);
        packagePath = string.Empty;
        try
        {
            archive = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException)
        {
            archive = null;
            return null;
        }

        if (archive.Entries.Count > MaxEntries
            || archive.GetEntry("META-INF/container.xml") is not { } containerEntry
            || Xml(containerEntry) is not { } container
            || container.Root?.Element(_container + "rootfiles")?.Elements(_container + "rootfile").FirstOrDefault()?.Attribute("full-path")?.Value is not { Length: > 0 } path
            || archive.GetEntry(path) is not { } packageEntry
            || Xml(packageEntry)?.Root is not { } package
            || package.Name != _opf + "package")
        {
            return null;
        }

        packagePath = path;
        return package;
    }

    private static BookMetadata Metadata(XElement package)
    {
        var metadata = package.Element(_opf + "metadata");
        if (metadata is null)
        {
            return BookMetadata.Empty;
        }

        // EPUB 3 refines an element by id with <meta refines="#id" property="file-as|role">; EPUB 2 uses opf: attributes.
        var refinements = metadata.Elements(_opf + "meta")
            .Where(meta => (string?)meta.Attribute("refines") is { Length: > 1 })
            .ToLookup(meta => ((string)meta.Attribute("refines")!)[1..], StringComparer.Ordinal);
        string? Refined(XElement element, string property) =>
            element.Attribute("id")?.Value is { } id ? refinements[id].FirstOrDefault(meta => (string?)meta.Attribute("property") == property)?.Value : null;

        var title = metadata.Elements(_dc + "title").FirstOrDefault();
        var authors = metadata.Elements(_dc + "creator")
            .Where(creator => (Refined(creator, "role") ?? creator.Attribute(_opf + "role")?.Value ?? "aut") == "aut")
            .Select(creator => (Name: BookText.Clean(creator.Value), SortName: BookText.Clean(Refined(creator, "file-as") ?? creator.Attribute(_opf + "file-as")?.Value)))
            .Where(author => author.Name is not null)
            .Select(author => (author.Name!, author.SortName))
            .DistinctBy(author => author.Item1.ToLowerInvariant())
            .Take(50)
            .ToArray();

        return new BookMetadata
        {
            Title = BookText.Clean(title?.Value),
            SortTitle = title is null ? null : BookText.Clean(Refined(title, "file-as")),
            Authors = authors,
            Publisher = BookText.Clean(metadata.Element(_dc + "publisher")?.Value),
            PublishedDate = BookFields.Date(metadata.Elements(_dc + "date").FirstOrDefault()?.Value),
            Language = BookFields.Language(metadata.Element(_dc + "language")?.Value),
            Isbn = metadata.Elements(_dc + "identifier").Select(identifier => BookFields.Isbn(identifier.Value)).FirstOrDefault(isbn => isbn is not null),
            Description = BookFields.Description(metadata.Element(_dc + "description")?.Value),
            Series = Series(metadata, refinements),
        };
    }

    // EPUB 3 "belongs-to-collection" (a series), else calibre's meta names, which most EPUB 2 files carry.
    private static (string Name, string? Position)? Series(XElement metadata, ILookup<string, XElement> refinements)
    {
        var collection = metadata.Elements(_opf + "meta").FirstOrDefault(meta => (string?)meta.Attribute("property") == "belongs-to-collection");
        if (collection is not null && BookText.Clean(collection.Value) is { } name)
        {
            var id = collection.Attribute("id")?.Value;
            var position = id is null ? null : refinements[id].FirstOrDefault(meta => (string?)meta.Attribute("property") == "group-position")?.Value;
            return (name, Position(position));
        }

        var calibre = metadata.Elements(_opf + "meta").ToDictionary(meta => (string?)meta.Attribute("name") ?? string.Empty, meta => (string?)meta.Attribute("content"), StringComparer.Ordinal);
        return calibre.GetValueOrDefault("calibre:series") is { } series && BookText.Clean(series) is { } calibreName
            ? (calibreName, Position(calibre.GetValueOrDefault("calibre:series_index")))
            : null;
    }

    private static string? Position(string? value) => value?.Trim() switch
    {
        { Length: > 0 and <= 20 } position => position.EndsWith(".0", StringComparison.Ordinal) ? position[..^2] : position,
        _ => null,
    };

    // EPUB 3: the manifest item with the "cover-image" property; EPUB 2: <meta name="cover" content="item id">.
    private static string? CoverHref(XElement package)
    {
        var manifest = package.Element(_opf + "manifest")?.Elements(_opf + "item").ToArray() ?? [];
        var item = manifest.FirstOrDefault(each => ((string?)each.Attribute("properties"))?.Split(' ').Contains("cover-image") == true);
        if (item is null && package.Element(_opf + "metadata")?.Elements(_opf + "meta").FirstOrDefault(meta => (string?)meta.Attribute("name") == "cover")?.Attribute("content")?.Value is { } id)
        {
            item = manifest.FirstOrDefault(each => (string?)each.Attribute("id") == id);
        }

        return item is not null && ((string?)item.Attribute("media-type"))?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) == true
            ? item.Attribute("href")?.Value
            : null;
    }

    // A manifest address is relative to the package document; it is looked up among the archive's own entry names, so
    // "../" can at most reach the archive's top.
    private static ZipArchiveEntry? Resolve(ZipArchive archive, string packagePath, string href)
    {
        var folder = packagePath.Contains('/', StringComparison.Ordinal) ? packagePath[..(packagePath.LastIndexOf('/') + 1)] : string.Empty;
        var segments = new List<string>();
        foreach (var segment in (folder + Uri.UnescapeDataString(href.Split('#')[0])).Split('/'))
        {
            if (segment is "" or ".")
            {
                continue;
            }

            if (segment == "..")
            {
                if (segments.Count == 0)
                {
                    return null;
                }

                segments.RemoveAt(segments.Count - 1);
                continue;
            }

            segments.Add(segment);
        }

        return segments.Count == 0 ? null : archive.GetEntry(string.Join('/', segments));
    }

    private static XDocument? Xml(ZipArchiveEntry entry) => ReadEntry(entry, MaxXmlBytes) is { } bytes ? SafeXml.TryLoad(new MemoryStream(bytes), MaxXmlBytes) : null;

    // Reads one entry up to a limit counted on what is inflated, never trusting the size the archive claims.
    private static byte[]? ReadEntry(ZipArchiveEntry entry, int maxBytes)
    {
        if (entry.Length > maxBytes)
        {
            return null;
        }

        try
        {
            using var stream = entry.Open();
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
            {
                if (buffer.Length + read > maxBytes)
                {
                    return null;
                }

                buffer.Write(chunk, 0, read);
            }

            return buffer.ToArray();
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }
}
