// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable, compiled once with a match timeout, 2026-10-11.
// Derived from: jellyfin/Emby.Naming/Common/EpisodeExpression.cs @ 83d0d0e

using System.Text.RegularExpressions;

namespace Stratos.Plugin.Video.Naming;

/// <summary>One regular expression for recognising a television episode in a path, with the flags that say how to read it.</summary>
internal sealed class EpisodeExpression
{
    /// <summary>Initializes a new instance of the <see cref="EpisodeExpression"/> class.</summary>
    /// <param name="expression">The regular expression.</param>
    /// <param name="byDate">Whether the expression finds a date (daily shows) instead of season and episode.</param>
    public EpisodeExpression(string expression, bool byDate = false)
    {
        Regex = NamingRegex.Create(expression);
        IsByDate = byDate;
    }

    /// <summary>Gets the compiled expression.</summary>
    public Regex Regex { get; }

    /// <summary>Gets a value indicating whether the expression finds a date (year, month, day).</summary>
    public bool IsByDate { get; }

    /// <summary>Gets a value indicating whether a bare number can match, so the expression gives false positives and runs late.</summary>
    public bool IsOptimistic { get; init; }

    /// <summary>
    /// Gets a value indicating whether the expression cuts one run of digits into season and episode (<c>203</c> is
    /// season 2, episode 3). Stratos: such a split is refused when the digits are a year or season 0 (GAPS #50).
    /// </summary>
    public bool ReadsSeasonFromDigits { get; init; }

    /// <summary>Gets a value indicating whether the expression uses named groups (<c>seasonnumber</c>, <c>epnumber</c>, <c>seriesname</c>).</summary>
    public bool IsNamed { get; init; }

    /// <summary>Gets a value indicating whether the expression can match an absolute episode number (no season).</summary>
    public bool SupportsAbsoluteEpisodeNumbers { get; init; } = true;

    /// <summary>Gets the date formats a by-date expression accepts.</summary>
    public IReadOnlyList<string> DateTimeFormats { get; init; } = [];
}
