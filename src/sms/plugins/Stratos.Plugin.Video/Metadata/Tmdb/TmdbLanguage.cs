// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Video.Metadata.Tmdb;

/// <summary>Turns the language of a request (an IETF BCP 47 tag) into what TMDb's <c>language</c> parameter takes.</summary>
internal static class TmdbLanguage
{
    /// <summary>The language TMDb answers in when none is asked for, and the one used to fill a missing description.</summary>
    public const string Fallback = "en-US";

    /// <summary>Reads a language tag.</summary>
    /// <param name="tag">A tag such as <c>hr</c>, <c>pt-BR</c>, <c>zh-Hans-CN</c>; may be <c>null</c> or nonsense.</param>
    /// <returns>The language (and region, when the tag has one) as TMDb writes it: <c>hr</c>, <c>pt-BR</c>; otherwise <see cref="Fallback"/>.</returns>
    public static string Normalize(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
        {
            return Fallback;
        }

        var parts = tag.Trim().Split('-', '_');
        var language = parts[0];
        if (language.Length is < 2 or > 3 || !language.All(char.IsAsciiLetter))
        {
            return Fallback;
        }

        language = language.ToLowerInvariant();
        var region = parts.Length > 1 ? parts[^1] : null;
        return region is { Length: 2 } && region.All(char.IsAsciiLetter)
            ? $"{language}-{region.ToUpperInvariant()}"
            : language;
    }

    /// <summary>Gets the language without its region.</summary>
    /// <param name="language">A value from <see cref="Normalize"/>.</param>
    /// <returns>The primary language: <c>pt</c> for <c>pt-BR</c>.</returns>
    public static string Primary(string language)
    {
        var dash = language.IndexOf('-', StringComparison.Ordinal);
        return dash < 0 ? language : language[..dash];
    }

    /// <summary>Tells whether the language is English (the fallback needs no second request then).</summary>
    /// <param name="language">A value from <see cref="Normalize"/>.</param>
    /// <returns><c>true</c> for <c>en</c> and its regions.</returns>
    public static bool IsEnglish(string language) => Primary(language) == "en";
}
