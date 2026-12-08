// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Microsoft.Data.Sqlite;
using Stratos.Core.Items.Queries;

namespace Stratos.Database.Sqlite;

/// <summary>
/// The text rules SQLite lacks and the schema needs: a Unicode collation for titles and a Unicode
/// lower-casing function for names that are unique whatever their casing.
/// </summary>
/// <remarks>
/// SQLite itself compares text byte by byte and folds the case of ASCII letters only, so "Čarobnjak" would
/// sort after "Zorro" and "ČOKOLADA" would not equal "čokolada". Both are registered on every connection
/// this provider opens (<see cref="SqliteConnections"/>); the schema uses them in indexes, so a tool that
/// opens the file without them can read it but cannot write to those tables.
/// </remarks>
internal static class SqliteText
{
    /// <summary>
    /// The collation of <c>sort_title</c> columns: the general Unicode order, in which č, ć, đ, š, ž sort
    /// as variants of c, d, s, z. It is not one language's alphabet; a profile in Croatian is sorted per request with <see cref="CroatianCollation"/> instead (I18N-04).
    /// </summary>
    public const string Collation = "stratos_unicode";

    /// <summary>The collation for a profile in Croatian (I18N-04, I18N-R1): <c>c &lt; č &lt; ć</c>, <c>d &lt; dž &lt; đ</c>, <c>s &lt; š</c>, <c>z &lt; ž</c>.</summary>
    public const string CroatianCollation = "stratos_hr";

    /// <summary>The SQL function that lower-cases any letter, not only ASCII ones.</summary>
    public const string LowerFunction = "stratos_lower";

    /// <summary>The SQL function that folds sort titles for A–Z filters.</summary>
    public const string SortNameFunction = "stratos_sort_name";

    private static readonly CompareInfo _compareInfo = CultureInfo.InvariantCulture.CompareInfo;
    private static readonly CompareInfo _croatianCompareInfo = CreateCroatianCompareInfo();

    /// <summary>
    /// Gets the version of the collation data (ICU). Indexes built with another version may be in the
    /// wrong order and are rebuilt (<see cref="SqliteDatabaseFile"/>).
    /// </summary>
    public static int CollationVersion => _compareInfo.Version.FullVersion;

    /// <summary>Compares two texts in linguistic order; texts that order the same are told apart by code point.</summary>
    /// <param name="left">The first text.</param>
    /// <param name="right">The second text.</param>
    /// <returns>Less than zero, zero, or greater than zero, as <paramref name="left"/> sorts before, with, or after <paramref name="right"/>.</returns>
    public static int Compare(string left, string right)
    {
        var order = _compareInfo.Compare(left, right, CompareOptions.None);
        return order != 0 ? order : string.CompareOrdinal(left, right);
    }

    /// <summary>Compares two texts in the Croatian alphabet; texts that order the same are told apart by code point.</summary>
    /// <param name="left">The first text.</param>
    /// <param name="right">The second text.</param>
    /// <returns>Less than zero, zero, or greater than zero, as <paramref name="left"/> sorts before, with, or after <paramref name="right"/>.</returns>
    public static int CompareCroatian(string left, string right)
    {
        var order = _croatianCompareInfo.Compare(left, right, CompareOptions.None);
        return order != 0 ? order : string.CompareOrdinal(left, right);
    }

    /// <summary>Lower-cases a text the same way on every machine.</summary>
    /// <param name="text">The text, or <c>null</c>.</param>
    /// <returns>The text in lower case, or <c>null</c>.</returns>
    public static string? ToLower(string? text) => text?.ToLowerInvariant();

    // A process in invariant-globalization mode has no Croatian rules; it then orders like everyone else instead of failing.
    private static CompareInfo CreateCroatianCompareInfo()
    {
        try
        {
            return CultureInfo.GetCultureInfo("hr-HR").CompareInfo;
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.InvariantCulture.CompareInfo;
        }
    }

    /// <summary>Registers the collation and the function on a connection.</summary>
    /// <param name="connection">An open connection.</param>
    public static void Register(SqliteConnection connection)
    {
        connection.CreateCollation(Collation, Compare);
        connection.CreateCollation(CroatianCollation, CompareCroatian);
        connection.CreateFunction<string?, string?>(LowerFunction, ToLower, isDeterministic: true);
        connection.CreateFunction<string, string>(SortNameFunction, BrowseNameFilter.SortKey, isDeterministic: true);
    }
}
