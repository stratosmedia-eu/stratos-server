// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Xml;
using System.Xml.Linq;
using Stratos.Core.Results;

namespace Stratos.Plugin.Podcasts.Feeds;

/// <summary>
/// Reads and writes OPML 2.0, the list format every podcast app imports and exports (POD-03). Reading is hardened like the
/// feed parser: no DTD, no resolver, a size limit and a subscription limit, and every title and address cleaned
/// (<see cref="PodcastText"/>). Addresses are only read here; fetching one goes through the address guard as always.
/// </summary>
public static class OpmlCodec
{
    /// <summary>Reads the subscriptions of an OPML file: every <c>outline</c> with an <c>xmlUrl</c>, at any depth (folders are flattened).</summary>
    /// <param name="document">The file's bytes.</param>
    /// <param name="maxBytes">The largest file accepted, in bytes.</param>
    /// <param name="maxSubscriptions">The most subscriptions kept.</param>
    /// <returns>The subscriptions, without duplicate addresses; <see cref="PodcastErrors.FeedTooLarge"/>; or <see cref="PodcastErrors.FeedInvalid"/> when the file is not well-formed OPML.</returns>
    public static Result<IReadOnlyList<PodcastSubscription>> Read(ReadOnlyMemory<byte> document, long maxBytes, int maxSubscriptions)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxSubscriptions);
        if (document.Length > maxBytes)
        {
            return PodcastErrors.FeedTooLarge;
        }

        XDocument xml;
        try
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersFromEntities = 1024,
                MaxCharactersInDocument = maxBytes,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
            };
            using var stream = new MemoryStream(document.ToArray(), writable: false);
            using var reader = XmlReader.Create(stream, settings);
            xml = XDocument.Load(reader, LoadOptions.None);
        }
        catch (XmlException)
        {
            return PodcastErrors.FeedInvalid;
        }

        if (xml.Root is not { } root || !string.Equals(root.Name.LocalName, "opml", StringComparison.OrdinalIgnoreCase) || root.Element("body") is not { } body)
        {
            return PodcastErrors.FeedInvalid;
        }

        IReadOnlyList<PodcastSubscription> subscriptions = body.Descendants("outline")
            .Select(outline => (Url: PodcastText.Url(outline.Attribute("xmlUrl")?.Value), Title: PodcastText.Line(outline.Attribute("title")?.Value ?? outline.Attribute("text")?.Value)))
            .Where(each => each.Url is not null)
            .DistinctBy(each => each.Url!.AbsoluteUri, StringComparer.Ordinal)
            .Take(maxSubscriptions)
            .Select(each => new PodcastSubscription(each.Title ?? each.Url!.Host, each.Url!))
            .ToArray();
        return Result.Success(subscriptions);
    }

    /// <summary>Writes subscriptions as an OPML 2.0 file.</summary>
    /// <param name="title">The title of the list.</param>
    /// <param name="subscriptions">The shows to list.</param>
    /// <returns>The file as UTF-8 bytes.</returns>
    public static byte[] Write(string title, IEnumerable<PodcastSubscription> subscriptions)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(subscriptions);
        var body = new XElement(
            "body",
            subscriptions.Select(each => new XElement(
                "outline",
                new XAttribute("type", "rss"),
                new XAttribute("text", each.Title),
                new XAttribute("title", each.Title),
                new XAttribute("xmlUrl", each.FeedUrl.AbsoluteUri))));
        var document = new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement("opml", new XAttribute("version", "2.0"), new XElement("head", new XElement("title", title)), body));
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, new XmlWriterSettings { Indent = true, Encoding = new System.Text.UTF8Encoding(false) }))
        {
            document.Save(writer);
        }

        return stream.ToArray();
    }
}
