// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.RegularExpressions;

namespace Stratos.MediaEngine.Commands;

/// <summary>Checks the names a command is built from (codecs, formats, filters, option names, labels).</summary>
/// <remarks>
/// Names are code, not data: they come from Stratos, never from a file or a request. Checking them anyway keeps a
/// mistake from turning into an argument FFmpeg reads differently (a name with <c>,</c> or <c>[</c> would change a
/// filter graph; one starting with <c>-</c> would be another option).
/// </remarks>
internal static partial class FfmpegName
{
    /// <summary>Checks a codec, format, filter, or filter option name: lower-case letters, digits, <c>_</c>.</summary>
    /// <param name="value">The name.</param>
    /// <param name="parameterName">The caller's parameter, for the exception.</param>
    /// <returns><paramref name="value"/>.</returns>
    /// <exception cref="ArgumentException">Thrown when the name has any other character, or is empty.</exception>
    public static string Require(string value, string parameterName)
    {
        ArgumentException.ThrowIfNullOrEmpty(value, parameterName);
        return NamePattern().IsMatch(value)
            ? value
            : throw new ArgumentException($"'{value}' is not a valid FFmpeg name (a-z, 0-9, _).", parameterName);
    }

    /// <summary>Checks an option name: <c>-</c> and then a name, with an optional stream specifier (<c>-b:v</c>, <c>-hls_time</c>).</summary>
    /// <param name="value">The option, with its <c>-</c>.</param>
    /// <param name="parameterName">The caller's parameter, for the exception.</param>
    /// <returns><paramref name="value"/>.</returns>
    /// <exception cref="ArgumentException">Thrown when the option is not in that form.</exception>
    public static string RequireOption(string value, string parameterName)
    {
        ArgumentException.ThrowIfNullOrEmpty(value, parameterName);
        return OptionPattern().IsMatch(value)
            ? value
            : throw new ArgumentException($"'{value}' is not a valid FFmpeg option (-name or -name:specifier).", parameterName);
    }

    /// <summary>Checks a link label of a filter graph (<c>0:v</c>, <c>scaled</c>), without its brackets.</summary>
    /// <param name="value">The label.</param>
    /// <param name="parameterName">The caller's parameter, for the exception.</param>
    /// <returns><paramref name="value"/>.</returns>
    /// <exception cref="ArgumentException">Thrown when the label has a character other than letters, digits, <c>_</c>, <c>:</c>, <c>.</c>.</exception>
    public static string RequireLabel(string value, string parameterName)
    {
        ArgumentException.ThrowIfNullOrEmpty(value, parameterName);
        return LabelPattern().IsMatch(value)
            ? value
            : throw new ArgumentException($"'{value}' is not a valid filter graph label (letters, digits, _, :, .).", parameterName);
    }

    [GeneratedRegex("^[a-z0-9_]+$", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    [GeneratedRegex("^-[a-z0-9_]+(:[a-z0-9_]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex OptionPattern();

    [GeneratedRegex("^[A-Za-z0-9_:.]+$", RegexOptions.CultureInvariant)]
    private static partial Regex LabelPattern();
}
