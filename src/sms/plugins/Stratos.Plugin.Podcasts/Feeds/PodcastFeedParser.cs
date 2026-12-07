// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Stratos.Core.Results;
using Stratos.Plugin.Podcasts.Model;

namespace Stratos.Plugin.Podcasts.Feeds;

/// <summary>
/// Reads an RSS 2.0 or Atom podcast feed, with the iTunes podcast tags. Hardened against hostile documents: no DTD (so no
/// external entities and no entity expansion), no resolver, a size limit, an episode limit, and every text and address
/// cleaned (<see cref="PodcastText"/>). A feed that is not well-formed is an error, never an exception.
/// </summary>
public static class PodcastFeedParser
{
    private static readonly XNamespace _atom = "http://www.w3.org/2005/Atom";
    private static readonly XNamespace _itunes = "http://www.itunes.com/dtds/podcast-1.0.dtd";
    private static readonly XNamespace _content = "http://purl.org/rss/1.0/modules/content/";

    /// <summary>Reads a feed.</summary>
    /// <param name="document">The feed's bytes.</param>
    /// <param name="maxBytes">The largest feed accepted, in bytes.</param>
    /// <param name="maxEpisodes">The most episodes kept; the feed's first ones (feeds list the newest first).</param>
    /// <returns>
    /// The feed; <see cref="PodcastErrors.FeedTooLarge"/>; <see cref="PodcastErrors.FeedInvalid"/> when it is not
    /// well-formed XML, has a DTD, or is neither RSS nor Atom; or <see cref="PodcastErrors.FeedUntitled"/>.
    /// </returns>
    public static Result<ParsedFeed> Parse(ReadOnlyMemory<byte> document, long maxBytes, int maxEpisodes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxEpisodes);
        if (document.Length > maxBytes)
        {
            return PodcastErrors.FeedTooLarge;
        }

        XDocument xml;
        try
        {
            xml = Load(document, maxBytes);
        }
        catch (XmlException)
        {
            return PodcastErrors.FeedInvalid;
        }

        if (xml.Root is not { } root)
        {
            return PodcastErrors.FeedInvalid;
        }

        if (root.Name == "rss" && root.Element("channel") is { } channel)
        {
            return Rss(channel, maxEpisodes);
        }

        return root.Name == _atom + "feed" ? Atom(root, maxEpisodes) : PodcastErrors.FeedInvalid;
    }

    private static XDocument Load(ReadOnlyMemory<byte> document, long maxBytes)
    {
        var settings = new XmlReaderSettings
        {
            // A DOCTYPE is refused outright: that is what closes external entities and "billion laughs" alike.
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersFromEntities = 1024,
            MaxCharactersInDocument = maxBytes,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            CloseInput = true,
        };
        using var stream = new MemoryStream(document.ToArray(), writable: false);
        using var reader = XmlReader.Create(stream, settings);
        return XDocument.Load(reader, LoadOptions.None);
    }

    private static Result<ParsedFeed> Rss(XElement channel, int maxEpisodes)
    {
        if (PodcastText.Line(channel.Element("title")?.Value) is not { } title)
        {
            return PodcastErrors.FeedUntitled;
        }

        var episodes = channel.Elements("item")
            .Select(RssEpisode)
            .OfType<ParsedEpisode>()
            .DistinctBy(episode => episode.FeedGuid, StringComparer.Ordinal)
            .Take(maxEpisodes)
            .ToArray();
        var ttl = int.TryParse(channel.Element("ttl")?.Value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var minutes) && minutes is > 0 and <= 7 * 24 * 60
            ? TimeSpan.FromMinutes(minutes)
            : (TimeSpan?)null;
        return new ParsedFeed(title)
        {
            Author = PodcastText.Line(channel.Element(_itunes + "author")?.Value ?? channel.Element("managingEditor")?.Value),
            Description = PodcastText.Description(channel.Element(_itunes + "summary")?.Value ?? channel.Element("description")?.Value),
            Language = Language(channel.Element("language")?.Value),
            Link = PodcastText.Url(channel.Element("link")?.Value),
            ImageUrl = PodcastText.Url(channel.Element(_itunes + "image")?.Attribute("href")?.Value ?? channel.Element("image")?.Element("url")?.Value),
            IsExplicit = Explicit(channel.Element(_itunes + "explicit")?.Value),
            TimeToLive = ttl,
            Episodes = episodes,
        };
    }

    private static ParsedEpisode? RssEpisode(XElement item)
    {
        var enclosure = item.Element("enclosure");
        if (PodcastText.Url(enclosure?.Attribute("url")?.Value) is not { } url)
        {
            return null;
        }

        var guid = Identifier(item.Element("guid")?.Value) ?? url.AbsoluteUri;
        var title = PodcastText.Line(item.Element("title")?.Value ?? item.Element(_itunes + "title")?.Value) ?? guid;
        return new ParsedEpisode(guid, Cut(title), url)
        {
            Description = PodcastText.Description(item.Element(_content + "encoded")?.Value ?? item.Element("description")?.Value ?? item.Element(_itunes + "summary")?.Value),
            PublishedAt = RssDate(item.Element("pubDate")?.Value),
            EnclosureType = PodcastText.Line(enclosure?.Attribute("type")?.Value),
            EnclosureLength = long.TryParse(enclosure?.Attribute("length")?.Value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var length) && length > 0 ? length : null,
            DurationMs = Duration(item.Element(_itunes + "duration")?.Value),
            SeasonNumber = Number(item.Element(_itunes + "season")?.Value),
            EpisodeNumber = Number(item.Element(_itunes + "episode")?.Value),
            EpisodeType = Type(item.Element(_itunes + "episodeType")?.Value),
            IsExplicit = Explicit(item.Element(_itunes + "explicit")?.Value),
            Link = PodcastText.Url(item.Element("link")?.Value),
            ImageUrl = PodcastText.Url(item.Element(_itunes + "image")?.Attribute("href")?.Value),
        };
    }

    private static Result<ParsedFeed> Atom(XElement feed, int maxEpisodes)
    {
        if (PodcastText.Line(feed.Element(_atom + "title")?.Value) is not { } title)
        {
            return PodcastErrors.FeedUntitled;
        }

        var episodes = feed.Elements(_atom + "entry")
            .Select(AtomEpisode)
            .OfType<ParsedEpisode>()
            .DistinctBy(episode => episode.FeedGuid, StringComparer.Ordinal)
            .Take(maxEpisodes)
            .ToArray();
        return new ParsedFeed(title)
        {
            Author = PodcastText.Line(feed.Element(_atom + "author")?.Element(_atom + "name")?.Value ?? feed.Element(_itunes + "author")?.Value),
            Description = PodcastText.Description(feed.Element(_atom + "subtitle")?.Value ?? feed.Element(_itunes + "summary")?.Value),
            Language = Language(feed.Attribute(XNamespace.Xml + "lang")?.Value),
            Link = PodcastText.Url(AtomLink(feed, "alternate")),
            ImageUrl = PodcastText.Url(feed.Element(_itunes + "image")?.Attribute("href")?.Value ?? feed.Element(_atom + "logo")?.Value),
            IsExplicit = Explicit(feed.Element(_itunes + "explicit")?.Value),
            Episodes = episodes,
        };
    }

    private static ParsedEpisode? AtomEpisode(XElement entry)
    {
        var enclosure = entry.Elements(_atom + "link").FirstOrDefault(link => (string?)link.Attribute("rel") == "enclosure");
        if (PodcastText.Url(enclosure?.Attribute("href")?.Value) is not { } url)
        {
            return null;
        }

        var guid = Identifier(entry.Element(_atom + "id")?.Value) ?? url.AbsoluteUri;
        var title = PodcastText.Line(entry.Element(_atom + "title")?.Value) ?? guid;
        return new ParsedEpisode(guid, Cut(title), url)
        {
            Description = PodcastText.Description(entry.Element(_atom + "content")?.Value ?? entry.Element(_atom + "summary")?.Value),
            PublishedAt = AtomDate(entry.Element(_atom + "published")?.Value ?? entry.Element(_atom + "updated")?.Value),
            EnclosureType = PodcastText.Line(enclosure?.Attribute("type")?.Value),
            EnclosureLength = long.TryParse(enclosure?.Attribute("length")?.Value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var length) && length > 0 ? length : null,
            DurationMs = Duration(entry.Element(_itunes + "duration")?.Value),
            SeasonNumber = Number(entry.Element(_itunes + "season")?.Value),
            EpisodeNumber = Number(entry.Element(_itunes + "episode")?.Value),
            EpisodeType = Type(entry.Element(_itunes + "episodeType")?.Value),
            IsExplicit = Explicit(entry.Element(_itunes + "explicit")?.Value),
            Link = PodcastText.Url(AtomLink(entry, "alternate")),
        };
    }

    private static string? AtomLink(XElement element, string rel) => element.Elements(_atom + "link")
        .FirstOrDefault(link => ((string?)link.Attribute("rel") ?? "alternate") == rel)?.Attribute("href")?.Value;

    // A guid is compared, not shown: kept as it is, only trimmed and bounded.
    private static string? Identifier(string? value) => value?.Trim() is { Length: > 0 and <= PodcastText.MaxUrlLength } trimmed ? trimmed : null;

    // The episode title becomes an item title, which has the same limit as a short text.
    private static string Cut(string title) => title.Length <= PodcastText.MaxShortLength ? title : title[..PodcastText.MaxShortLength];

    private static string? Language(string? value) =>
        PodcastText.Line(value) is { Length: <= 35 } language && language.All(character => char.IsAsciiLetterOrDigit(character) || character == '-')
            ? language
            : null;

    private static bool? Explicit(string? value) => value?.Trim().ToUpperInvariant() switch
    {
        "YES" or "TRUE" or "EXPLICIT" => true,
        "NO" or "FALSE" or "CLEAN" => false,
        _ => null,
    };

    private static EpisodeType Type(string? value) => value?.Trim().ToUpperInvariant() switch
    {
        "TRAILER" => EpisodeType.Trailer,
        "BONUS" => EpisodeType.Bonus,
        _ => EpisodeType.Full,
    };

    private static int? Number(string? value) =>
        int.TryParse(value?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number is > 0 and < 100_000 ? number : null;

    /// <summary>Reads <c>itunes:duration</c>: seconds (<c>3600</c>, <c>3600.5</c>), <c>MM:SS</c>, or <c>HH:MM:SS</c>.</summary>
    internal static long? Duration(string? value)
    {
        var parts = value?.Trim().Split(':');
        if (parts is not { Length: >= 1 and <= 3 } || parts.Any(part => part.Length is 0 or > 9))
        {
            return null;
        }

        var seconds = 0.0;
        foreach (var part in parts)
        {
            if (!double.TryParse(part, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
            {
                return null;
            }

            seconds = (seconds * 60) + number;
        }

        return seconds is > 0 and < 1_000_000 ? (long)Math.Round(seconds * 1000) : null;
    }

    /// <summary>Reads an RSS date (RFC 822, as feeds write it: with or without the day name, with a zone name or offset).</summary>
    internal static DateTimeOffset? RssDate(string? value)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > 64)
        {
            return null;
        }

        // RFC 822 zone names .NET does not read; the rest ("+0200", "GMT", "Z") it does.
        foreach (var (name, offset) in new[] { (" UT", " +0000"), (" EST", " -0500"), (" EDT", " -0400"), (" CST", " -0600"), (" CDT", " -0500"), (" MST", " -0700"), (" MDT", " -0600"), (" PST", " -0800"), (" PDT", " -0700") })
        {
            if (text.EndsWith(name, StringComparison.OrdinalIgnoreCase))
            {
                text = text[..^name.Length] + offset;
                break;
            }
        }

        return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeUniversal, out var date)
            ? date.ToUniversalTime()
            : null;
    }

    private static DateTimeOffset? AtomDate(string? value) =>
        DateTimeOffset.TryParse(value?.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) ? date.ToUniversalTime() : null;
}
