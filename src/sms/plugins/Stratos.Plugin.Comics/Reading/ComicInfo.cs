// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Xml.Linq;
using Stratos.Plugin.Comics.Model;

namespace Stratos.Plugin.Comics.Reading;

/// <summary>
/// What a <c>ComicInfo.xml</c> (the Anansi schema, v2.0/2.1) says about a comic, read with the hardened XML settings. Any
/// field may be missing; a document that is not ComicInfo reads as empty.
/// </summary>
public sealed record ComicInfo
{
    /// <summary>The largest ComicInfo.xml read, in bytes.</summary>
    public const int MaxBytes = 1024 * 1024;

    /// <summary>Gets ComicInfo that says nothing.</summary>
    public static ComicInfo Empty { get; } = new();

    /// <summary>Gets the title of this issue, or <c>null</c>.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the series name, or <c>null</c>.</summary>
    public string? Series { get; init; }

    /// <summary>Gets the ComicInfo series group, or <c>null</c>.</summary>
    public string? SeriesGroup { get; init; }

    /// <summary>Gets the ComicInfo story arc, or <c>null</c>.</summary>
    public string? StoryArc { get; init; }

    /// <summary>Gets the issue number as written, or <c>null</c>.</summary>
    public string? Number { get; init; }

    /// <summary>Gets the volume, or <c>null</c>.</summary>
    public int? Volume { get; init; }

    /// <summary>Gets the summary as plain text, or <c>null</c>.</summary>
    public string? Summary { get; init; }

    /// <summary>Gets the publisher, or <c>null</c>.</summary>
    public string? Publisher { get; init; }

    /// <summary>Gets the year, or <c>null</c>.</summary>
    public int? Year { get; init; }

    /// <summary>Gets the month (1–12), or <c>null</c>.</summary>
    public int? Month { get; init; }

    /// <summary>Gets the day (1–31), or <c>null</c>.</summary>
    public int? Day { get; init; }

    /// <summary>Gets the language code, or <c>null</c>.</summary>
    public string? Language { get; init; }

    /// <summary>Gets whether it is manga.</summary>
    public bool IsManga { get; init; }

    /// <summary>Gets which way the pages turn.</summary>
    public ReadingDirection Direction { get; init; } = ReadingDirection.Ltr;

    /// <summary>Gets the age rating as written, or <c>null</c>.</summary>
    public string? AgeRating { get; init; }

    /// <summary>Gets the credits, in order within each role.</summary>
    public IReadOnlyList<ComicCredit> Credits { get; init; } = [];

    /// <summary>Gets what ComicInfo says about pages, by the page's index in reading order.</summary>
    public IReadOnlyDictionary<int, ComicPage> Pages { get; init; } = new Dictionary<int, ComicPage>();

    /// <summary>Gets the published date from year, month and day, as precise as they are given.</summary>
    public string? PublishedDate
    {
        get
        {
            if (Year is not { } year || year is < 1 or > 9999)
            {
                return null;
            }

            if (Month is not { } month || month is < 1 or > 12)
            {
                return year.ToString("0000", CultureInfo.InvariantCulture);
            }

            return Day is { } day && day >= 1 && day <= DateTime.DaysInMonth(year, month)
                ? string.Create(CultureInfo.InvariantCulture, $"{year:0000}-{month:00}-{day:00}")
                : string.Create(CultureInfo.InvariantCulture, $"{year:0000}-{month:00}");
        }
    }

    /// <summary>Reads a ComicInfo.xml.</summary>
    /// <param name="document">The document's bytes.</param>
    /// <returns>What it says; <see cref="Empty"/> when it is not well-formed, has a DTD, is too large, or is not ComicInfo.</returns>
    public static ComicInfo Parse(ReadOnlySpan<byte> document)
    {
        if (document.Length > MaxBytes || SafeXml.TryLoad(new MemoryStream(document.ToArray()), MaxBytes)?.Root is not { } root || root.Name.LocalName != "ComicInfo")
        {
            return Empty;
        }

        string? Text(string name) => root.Elements().FirstOrDefault(element => element.Name.LocalName == name)?.Value;
        var manga = Text("Manga")?.Trim();
        return new ComicInfo
        {
            Title = ComicText.Clean(Text("Title")),
            Series = ComicText.Clean(Text("Series")),
            SeriesGroup = ComicText.Clean(Text("SeriesGroup")),
            StoryArc = ComicText.Clean(Text("StoryArc")),
            Number = ComicText.Clean(Text("Number")) is { Length: <= 20 } number ? number : null,
            Volume = Int(Text("Volume"), 0, 100_000),
            Summary = ComicText.Summary(Text("Summary")),
            Publisher = ComicText.Clean(Text("Publisher")),
            Year = Int(Text("Year"), 1, 9999),
            Month = Int(Text("Month"), 1, 12),
            Day = Int(Text("Day"), 1, 31),
            Language = ComicText.Clean(Text("LanguageISO")) is { Length: <= 35 } language && language.All(character => char.IsAsciiLetterOrDigit(character) || character == '-') ? language : null,
            IsManga = manga is "Yes" or "YesAndRightToLeft",
            Direction = manga == "YesAndRightToLeft" ? ReadingDirection.Rtl : ReadingDirection.Ltr,
            AgeRating = ComicText.Clean(Text("AgeRating")) is { } rating && rating != "Unknown" ? rating : null,
            Credits = ReadCredits(Text),
            Pages = ReadPages(root),
        };
    }

    // A credit element holds a comma-separated list of names.
    private static ComicCredit[] ReadCredits(Func<string, string?> text) =>
        [.. ComicCredit.Roles.SelectMany(role => (text(role.Element) ?? string.Empty)
            .Split(',')
            .Select(ComicText.Clean)
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(50)
            .Select(name => new ComicCredit(role.Role, name)))];

    private static Dictionary<int, ComicPage> ReadPages(XElement root)
    {
        var pages = new Dictionary<int, ComicPage>();
        foreach (var page in root.Elements().FirstOrDefault(element => element.Name.LocalName == "Pages")?.Elements().Where(element => element.Name.LocalName == "Page").Take(10_000) ?? [])
        {
            if (Int((string?)page.Attribute("Image"), 0, 100_000) is not { } index || pages.ContainsKey(index))
            {
                continue;
            }

            pages[index] = new ComicPage(string.Empty, 0)
            {
                Type = Enum.TryParse<PageType>((string?)page.Attribute("Type"), ignoreCase: true, out var type) && Enum.IsDefined(type) ? type : PageType.Story,
                IsDoublePage = string.Equals((string?)page.Attribute("DoublePage"), "true", StringComparison.OrdinalIgnoreCase),
                Width = Int((string?)page.Attribute("ImageWidth"), 1, 100_000),
                Height = Int((string?)page.Attribute("ImageHeight"), 1, 100_000),
            };
        }

        return pages;
    }

    private static int? Int(string? value, int min, int max) =>
        int.TryParse(value?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= min && number <= max ? number : null;
}
