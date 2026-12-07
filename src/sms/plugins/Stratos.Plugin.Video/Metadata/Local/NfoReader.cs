// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Sdk.Items;

namespace Stratos.Plugin.Video.Metadata.Local;

/// <summary>
/// Reads the Kodi <c>.nfo</c> documents <c>movie</c>, <c>tvshow</c>, <c>season</c>, and <c>episodedetails</c> into
/// <see cref="ItemMetadata"/>.
/// </summary>
/// <remarks>
/// <para>
/// Written from Kodi's NFO documentation, not from any other project's reader. An <c>.nfo</c> is untrusted
/// input: it comes from a folder the owner may have downloaded from anywhere. The XML is read with DTDs
/// prohibited and no resolver (no entity expansion, no external entity), characters are checked, the size
/// and the nesting are capped, and every failure is "no local metadata", never an exception.
/// </para>
/// <para>
/// An <c>.nfo</c> that holds only a URL (<c>https://www.themoviedb.org/movie/603</c>), or a URL line before
/// the XML, is read for the ids in the URL.
/// </para>
/// </remarks>
internal static partial class NfoReader
{
    /// <summary>The largest <c>.nfo</c> that is read, in bytes.</summary>
    public const int MaxBytes = 1024 * 1024;

    private const int MaxDepth = 16;
    private const int MaxTitleLength = 500;
    private const int MaxTextLength = 20_000;
    private const int MaxGenres = 20;
    private const int MaxUrlTextLength = 64 * 1024;

    /// <summary>Reads an <c>.nfo</c> document.</summary>
    /// <param name="content">The bytes of the file, at most <see cref="MaxBytes"/>.</param>
    /// <param name="root">The root element the item needs: <c>movie</c>, <c>tvshow</c>, <c>season</c>, or <c>episodedetails</c>.</param>
    /// <returns>
    /// What the document says, or <c>null</c> when it is too large, not well-formed, has another root element,
    /// or says nothing usable.
    /// </returns>
    public static ItemMetadata? Read(ReadOnlySpan<byte> content, string root) =>
        Read(content, root, out _);

    /// <summary>Reads an <c>.nfo</c> document and outputs any season number.</summary>
    /// <param name="content">The bytes of the file, at most <see cref="MaxBytes"/>.</param>
    /// <param name="root">The root element the item needs: <c>movie</c>, <c>tvshow</c>, <c>season</c>, or <c>episodedetails</c>.</param>
    /// <param name="seasonNumber">The parsed season number, or <c>null</c>.</param>
    /// <returns>What the document says, or <c>null</c>.</returns>
    internal static ItemMetadata? Read(ReadOnlySpan<byte> content, string root, out int? seasonNumber)
    {
        seasonNumber = null;
        ArgumentNullException.ThrowIfNull(root);
        if (content.Length is 0 or > MaxBytes)
        {
            return null;
        }

        string text;
        try
        {
            text = new UTF8Encoding(false, throwOnInvalidBytes: false).GetString(content).TrimStart('﻿');
        }
        catch (ArgumentException)
        {
            return null;
        }

        var start = text.IndexOf('<', StringComparison.Ordinal);
        if (start < 0)
        {
            return FromUrls(text);
        }

        var urlPrefix = start > 0 ? FromUrls(text[..start]) : null;
        Parsed? parsed;
        try
        {
            parsed = Parse(text[start..], root);
        }
        catch (XmlException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (FormatException)
        {
            return null;
        }

        if (parsed is null)
        {
            return null;
        }

        seasonNumber = parsed.SeasonNumber;
        var metadata = parsed.ToMetadata();
        if (urlPrefix is not null && urlPrefix.ExternalIds.Values.Count > 0)
        {
            metadata = metadata with { ExternalIds = Merge(metadata.ExternalIds, urlPrefix.ExternalIds) };
        }

        if (IsEmpty(metadata))
        {
            seasonNumber = null;
            return null;
        }

        return metadata;
    }

    private static Parsed? Parse(string xml, string root)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            CheckCharacters = true,
            MaxCharactersInDocument = MaxBytes,
            MaxCharactersFromEntities = 0,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            ConformanceLevel = ConformanceLevel.Fragment,
        };

        using var stringReader = new StringReader(xml);
        using var reader = XmlReader.Create(stringReader, settings);

        // The first element is the document; whatever follows it (a URL line, a second document) is ignored.
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (!string.Equals(reader.LocalName, root, StringComparison.Ordinal))
            {
                return null;
            }

            var parsed = new Parsed();
            ReadChildren(reader, parsed);
            return parsed;
        }

        return null;
    }

    private static void ReadChildren(XmlReader reader, Parsed parsed)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        var rootDepth = reader.Depth;
        reader.Read();
        while (!reader.EOF && reader.Depth > rootDepth)
        {
            if (reader.Depth > MaxDepth)
            {
                throw new InvalidOperationException("The document is nested too deeply.");
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
                continue;
            }

            // Both branches leave the reader on the node after the element.
            var name = reader.LocalName.ToLowerInvariant();
            if (Parsed.Wants(name))
            {
                var type = reader.GetAttribute("type");
                parsed.Add(name, type, ReadText(reader));
            }
            else
            {
                SkipChecked(reader);
            }
        }
    }

    // Skip() without the depth limit would walk through any nesting; a flat Kodi document never needs it.
    private static void SkipChecked(XmlReader reader)
    {
        var depth = reader.Depth;
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return;
        }

        while (reader.Read())
        {
            if (reader.Depth > MaxDepth)
            {
                throw new InvalidOperationException("The document is nested too deeply.");
            }

            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                reader.Read();
                return;
            }
        }
    }

    // The text of the element the reader stands on, with the text of its children; leaves the reader on the next node.
    private static string ReadText(XmlReader reader)
    {
        var depth = reader.Depth;
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return string.Empty;
        }

        var builder = new StringBuilder();
        while (reader.Read())
        {
            if (reader.Depth > MaxDepth)
            {
                throw new InvalidOperationException("The document is nested too deeply.");
            }

            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                reader.Read();
                break;
            }

            if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace
                && builder.Length < MaxTextLength)
            {
                builder.Append(reader.Value);
            }
        }

        return builder.ToString().Trim();
    }

    private static ItemMetadata? FromUrls(string text)
    {
        if (text.Length > MaxUrlTextLength)
        {
            text = text[..MaxUrlTextLength];
        }

        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            if (TmdbUrl().Match(text) is { Success: true } tmdb)
            {
                ids[ExternalIdProviders.Tmdb] = tmdb.Groups[1].Value;
            }

            if (ImdbUrl().Match(text) is { Success: true } imdb)
            {
                ids[ExternalIdProviders.Imdb] = imdb.Groups[1].Value;
            }

            if (TvdbUrl().Match(text) is { Success: true } tvdb)
            {
                ids[ExternalIdProviders.Tvdb] = tvdb.Groups[1].Value;
            }
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }

        return ids.Count == 0 ? null : new ItemMetadata { ExternalIds = new ExternalIdsDto(ids) };
    }

    private static ExternalIdsDto Merge(ExternalIdsDto preferred, ExternalIdsDto other)
    {
        var merged = new Dictionary<string, string>(other.Values, StringComparer.Ordinal);
        foreach (var (provider, value) in preferred.Values)
        {
            merged[provider] = value;
        }

        return new ExternalIdsDto(merged);
    }

    private static bool IsEmpty(ItemMetadata metadata) =>
        metadata.Title is null && metadata.OriginalTitle is null && metadata.SortTitle is null && metadata.Overview is null
        && metadata.Year is null && metadata.PremiereDate is null && metadata.RuntimeMs is null
        && metadata.Genres.Count == 0 && metadata.ContentRatings.Count == 0 && metadata.ExternalIds.Values.Count == 0;

    internal static ContentRatingValue? ParseRating(string value)
    {
        var label = value.Trim();
        if (label.StartsWith("Rated ", StringComparison.OrdinalIgnoreCase))
        {
            label = label[6..].Trim();
        }

        if (label.Length is 0 or > 40)
        {
            return null;
        }

        var country = "US";
        var colon = label.IndexOf(':', StringComparison.Ordinal);
        if (colon > 0)
        {
            var prefix = label[..colon].Trim();
            var code = CountryCode(prefix);
            if (code is not null)
            {
                country = code;
                label = label[(colon + 1)..].Trim();
            }
        }

        return label.Length == 0 ? null : new ContentRatingValue(country, label);
    }

    private static string? CountryCode(string prefix) => prefix.ToLowerInvariant() switch
    {
        "uk" or "gb" or "united kingdom" => "GB",
        "us" or "usa" or "united states" => "US",
        "de" or "germany" => "DE",
        "fr" or "france" => "FR",
        "es" or "spain" => "ES",
        "it" or "italy" => "IT",
        "ca" or "canada" => "CA",
        "au" or "australia" => "AU",
        "nl" or "netherlands" => "NL",
        "jp" or "japan" => "JP",
        "br" or "brazil" => "BR",
        "nz" or "new zealand" => "NZ",
        "hr" or "croatia" => "HR",
        _ => prefix.Length == 2 && char.IsAsciiLetter(prefix[0]) && char.IsAsciiLetter(prefix[1]) ? prefix.ToUpperInvariant() : null,
    };

    internal readonly record struct ContentRatingValue(string Country, string Label);

    [GeneratedRegex(@"themoviedb\.org/(?:movie|tv)/([0-9]{1,12})", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TmdbUrl();

    [GeneratedRegex(@"imdb\.com/title/(tt[0-9]{1,10})", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ImdbUrl();

    [GeneratedRegex(@"thetvdb\.com/[^\s]*?[?&]id=([0-9]{1,12})", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TvdbUrl();

    // What the document says, collected while reading, turned into ItemMetadata at the end.
    private sealed partial class Parsed
    {
        private static readonly HashSet<string> Wanted = new(StringComparer.Ordinal)
        {
            "title", "originaltitle", "sorttitle", "year", "premiered", "releasedate", "aired", "plot", "outline",
            "runtime", "genre", "tmdbid", "imdbid", "tvdbid", "id", "uniqueid", "mpaa", "certification",
            "seasonnumber",
        };

        private readonly Dictionary<string, string> _ids = new(StringComparer.Ordinal);
        private readonly List<string> _genres = [];
        private readonly List<ContentRatingValue> _ratings = [];
        private string? _title;
        private string? _originalTitle;
        private string? _sortTitle;
        private string? _plot;
        private string? _outline;
        private string? _legacyId;
        private int? _year;
        private int? _seasonNumber;
        private DateOnly? _date;
        private DateOnly? _releaseDate;
        private long? _runtimeMs;

        public static bool Wants(string name) => Wanted.Contains(name);

        public int? SeasonNumber => _seasonNumber;

        public void Add(string name, string? type, string value)
        {
            if (value.Length == 0)
            {
                return;
            }

            switch (name)
            {
                case "title": _title ??= Limit(value, MaxTitleLength); break;
                case "originaltitle": _originalTitle ??= Limit(value, MaxTitleLength); break;
                case "sorttitle": _sortTitle ??= Limit(value, MaxTitleLength); break;
                case "plot": _plot ??= Limit(value, MaxTextLength); break;
                case "outline": _outline ??= Limit(value, MaxTextLength); break;
                case "year":
                    if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var year) && year is >= 1800 and <= 2200)
                    {
                        _year ??= year;
                    }

                    break;
                case "premiered" or "aired": _date ??= ParseDate(value); break;
                case "releasedate": _releaseDate ??= ParseDate(value); break;
                case "runtime": _runtimeMs ??= ParseRuntime(value); break;
                case "genre": AddGenres(value); break;
                case "tmdbid": AddId(ExternalIdProviders.Tmdb, value); break;
                case "imdbid": AddId(ExternalIdProviders.Imdb, value); break;
                case "tvdbid": AddId(ExternalIdProviders.Tvdb, value); break;
                case "id": _legacyId ??= value; break;
                case "uniqueid": AddUniqueId(type, value); break;
                case "mpaa" or "certification": AddRating(value); break;
                case "seasonnumber":
                    if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var seasonNumber) && seasonNumber >= 0)
                    {
                        _seasonNumber ??= seasonNumber;
                    }

                    break;
            }
        }

        public ItemMetadata ToMetadata()
        {
            // The older <id> is an IMDb id (movies) or a TVDB id (shows) when no typed id says so.
            if (_legacyId is { } legacy)
            {
                AddId(legacy.StartsWith("tt", StringComparison.OrdinalIgnoreCase) ? ExternalIdProviders.Imdb : ExternalIdProviders.Tvdb, legacy);
            }

            var date = _date ?? _releaseDate;
            var title = _title ?? (_seasonNumber is { } num ? (num == 0 ? "Specials" : $"Season {num}") : null);
            return new ItemMetadata
            {
                Title = title,
                OriginalTitle = _originalTitle,
                SortTitle = _sortTitle,
                Overview = _plot ?? _outline,
                Year = _year ?? date?.Year,
                PremiereDate = date,
                RuntimeMs = _runtimeMs,
                Genres = _genres.ToArray(),
                ContentRatings = _ratings
                    .Select(rating => new MetadataContentRating(rating.Country, rating.Label, Tmdb.ContentRatingNormalizer.ToMinimumAge(rating.Country, rating.Label)))
                    .ToArray(),
                ExternalIds = _ids.Count == 0 ? ExternalIdsDto.Empty : new ExternalIdsDto(_ids),
            };
        }

        private static string Limit(string value, int length) => value.Length <= length ? value : value[..length];

        private static DateOnly? ParseDate(string value) =>
            DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

        // Minutes, as "120" or "120 min"; a number of seconds written as minutes is not guessed at.
        private static long? ParseRuntime(string value)
        {
            var end = 0;
            while (end < value.Length && char.IsAsciiDigit(value[end]))
            {
                end++;
            }

            return end is > 0 and <= 5
                && int.TryParse(value.AsSpan(0, end), NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
                && minutes is > 0 and <= 10_000
                    ? minutes * 60_000L
                    : null;
        }

        private void AddGenres(string value)
        {
            foreach (var part in value.Split(" / ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                var genre = Limit(part, 100);
                if (_genres.Count < MaxGenres && !_genres.Contains(genre, StringComparer.OrdinalIgnoreCase))
                {
                    _genres.Add(genre);
                }
            }
        }

        private void AddUniqueId(string? type, string value)
        {
            var provider = type?.Trim().ToLowerInvariant() switch
            {
                "tmdb" or "themoviedb" => ExternalIdProviders.Tmdb,
                "imdb" => ExternalIdProviders.Imdb,
                "tvdb" or "thetvdb" => ExternalIdProviders.Tvdb,
                _ => null,
            };
            if (provider is not null)
            {
                AddId(provider, value);
            }
        }

        private void AddId(string provider, string value)
        {
            var id = value.Trim();
            var valid = provider == ExternalIdProviders.Imdb
                ? id.Length is > 2 and <= 12 && id.StartsWith("tt", StringComparison.Ordinal) && id.AsSpan(2).IndexOfAnyExceptInRange('0', '9') < 0
                : id.Length is > 0 and <= 12 && id.AsSpan().IndexOfAnyExceptInRange('0', '9') < 0;
            if (valid)
            {
                _ids.TryAdd(provider, id);
            }
        }

        private void AddRating(string value)
        {
            if (ParseRating(value) is { } rating && _ratings.Count < 10 && !_ratings.Contains(rating))
            {
                _ratings.Add(rating);
            }
        }
    }
}
