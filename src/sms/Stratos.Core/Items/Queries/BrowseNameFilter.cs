// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using System.Text.RegularExpressions;

namespace Stratos.Core.Items.Queries;

/// <summary>Optional prefix and range filters on the name used for the A–Z index.</summary>
public readonly partial record struct BrowseNameFilter
{
    /// <summary>The combining marks removed from decomposed Latin letters, shared with the PostgreSQL expression.</summary>
    public const string CombiningMarks = "[\u0300-\u036f\u1ab0-\u1aff\u1dc0-\u1dff\u20d0-\u20ff\ufe20-\ufe2f]";

    /// <summary>Latin letters with no canonical ASCII decomposition and lowercase ASCII letters.</summary>
    public const string FoldFrom = "ĐđÐðØøŁłĦħıŦŧŊŋabcdefghijklmnopqrstuvwxyz";

    /// <summary>The corresponding ASCII replacements.</summary>
    public const string FoldTo = "DDDDOOLLHHITTNNABCDEFGHIJKLMNOPQRSTUVWXYZ";

    private static readonly (string From, string To)[] _expansions =
        [("Æ", "AE"), ("æ", "AE"), ("Œ", "OE"), ("œ", "OE"), ("Þ", "TH"), ("þ", "TH"), ("ß", "SS"), ("ẞ", "SS")];

    /// <summary>Folds the three optional bounds once before filtering an item list.</summary>
    /// <param name="startsWith">Literal prefix, or # for all non-A–Z initial characters.</param>
    /// <param name="lessThan">Exclusive upper bound.</param>
    /// <param name="startsWithOrGreater">Inclusive lower bound.</param>
    public BrowseNameFilter(string? startsWith, string? lessThan, string? startsWithOrGreater = null)
    {
        StartsWith = FilterKey(startsWith);
        LessThan = FilterKey(lessThan);
        StartsWithOrGreater = FilterKey(startsWithOrGreater);
    }

    /// <summary>Gets the folded literal prefix.</summary>
    public string? StartsWith { get; }

    /// <summary>Gets the folded exclusive upper bound.</summary>
    public string? LessThan { get; }

    /// <summary>Gets the folded inclusive lower bound.</summary>
    public string? StartsWithOrGreater { get; }

    /// <summary>Gets a value indicating whether there is no name restriction.</summary>
    public bool IsEmpty => StartsWith is null && LessThan is null && StartsWithOrGreater is null;

    /// <summary>Gets the fixed ligature expansions shared by both database providers.</summary>
    public static ReadOnlySpan<(string From, string To)> Expansions => _expansions;

    /// <summary>Checks an optional filter against the length and character rules of a sort title.</summary>
    /// <param name="value">One filter value.</param>
    /// <returns>Whether it is absent or valid.</returns>
    public static bool IsValid(string? value) =>
        string.IsNullOrWhiteSpace(value) || DomainRules.NormalizeText(value, MediaItem.MaxTitleLength) is not null;

    /// <summary>Folds a sort title for A–Z comparisons. Titles outside A–Z sort under #, before A.</summary>
    /// <param name="name">The stored sort title.</param>
    /// <returns>The folded key, with the bucket as its first character.</returns>
    public static string SortKey(string name)
    {
        var normalized = Accents().Replace(name.Normalize(NormalizationForm.FormD), string.Empty);
        foreach (var (from, to) in Expansions)
        {
            normalized = normalized.Replace(from, to, StringComparison.Ordinal);
        }

        var key = new StringBuilder(normalized.Length + 1);
        foreach (var character in normalized)
        {
            var position = FoldFrom.IndexOf(character, StringComparison.Ordinal);
            key.Append(position < 0 ? character : FoldTo[position]);
        }

        if (key.Length == 0 || !char.IsAsciiLetterUpper(key[0]))
        {
            key.Insert(0, '#');
        }

        return key.ToString();
    }

    /// <summary>Applies the same name restriction to an already visible collection's sort name.</summary>
    /// <param name="sortName">The sort name of the collection.</param>
    /// <returns>Whether the collection matches the requested bounds.</returns>
    public bool Matches(string sortName)
    {
        if (IsEmpty)
        {
            return true;
        }

        var key = SortKey(sortName);
        return (StartsWith is null || key.StartsWith(StartsWith, StringComparison.Ordinal))
            && (LessThan is null || Compare(key, LessThan) < 0)
            && (StartsWithOrGreater is null || Compare(key, StartsWithOrGreater) >= 0);
    }

    private static string? FilterKey(string? value)
    {
        var trimmed = value?.Trim();
        return trimmed switch
        {
            null or "" => null,
            "#" => "#",
            _ => SortKey(trimmed),
        };
    }

    // The database queries use a binary UTF-8 comparison, including for names with supplementary characters.
    private static int Compare(string left, string right) =>
        Encoding.UTF8.GetBytes(left).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(right));

    [GeneratedRegex(CombiningMarks)]
    private static partial Regex Accents();
}
