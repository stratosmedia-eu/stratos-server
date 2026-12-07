// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core;

/// <summary>Small checks that several entities share. Each returns <c>null</c> when the input breaks the rule.</summary>
internal static class DomainRules
{
    /// <summary>Trims a text and checks that it is not empty, not longer than allowed, and free of control characters.</summary>
    /// <param name="value">The text as it came in.</param>
    /// <param name="maxLength">The largest number of characters allowed after trimming.</param>
    /// <returns>The trimmed text, or <c>null</c> when it breaks a rule.</returns>
    internal static string? NormalizeText(string? value, int maxLength)
    {
        var text = value?.Trim();
        return string.IsNullOrEmpty(text) || text.Length > maxLength || text.Any(char.IsControl) ? null : text;
    }

    /// <summary>Checks an ISO 3166-1 alpha-2 country code and converts it to upper case.</summary>
    /// <param name="value">The country code as it came in (<c>de</c>, <c>US</c>).</param>
    /// <returns>The code in upper case, or <c>null</c> when it is not two ASCII letters.</returns>
    internal static string? NormalizeCountry(string? value)
    {
        var text = value?.Trim();
        return text is { Length: 2 } && char.IsAsciiLetter(text[0]) && char.IsAsciiLetter(text[1])
            ? text.ToUpperInvariant()
            : null;
    }

    /// <summary>Checks a language tag as used by the clients: 2 or 3 letters, then optional subtags of 2 to 8 letters or digits (<c>hr</c>, <c>en-GB</c>, <c>zh-Hant</c>).</summary>
    /// <param name="value">The tag as it came in.</param>
    /// <returns><c>true</c> when the tag has that form.</returns>
    internal static bool IsLanguageTag(string value)
    {
        if (value.Length is < 2 or > 35)
        {
            return false;
        }

        var parts = value.Split('-');
        return parts[0].Length is 2 or 3
            && parts[0].All(char.IsAsciiLetterLower)
            && parts.Skip(1).All(part => part.Length is >= 2 and <= 8 && part.All(char.IsAsciiLetterOrDigit));
    }

    /// <summary>Throws when an identifier the server itself supplies is the empty GUID.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="paramName">The name of the parameter that carries it.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is <see cref="Guid.Empty"/>.</exception>
    internal static void RequireId(Guid id, string paramName)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("An identifier cannot be the empty GUID.", paramName);
        }
    }

    /// <summary>Converts a created/changed pair of timestamps to UTC and checks their order.</summary>
    /// <param name="createdAt">When the entity was created.</param>
    /// <param name="updatedAt">When it last changed, or <c>null</c> for "never since it was created".</param>
    /// <param name="paramName">The name of the parameter that carries <paramref name="updatedAt"/>.</param>
    /// <returns>Both timestamps in UTC.</returns>
    /// <exception cref="ArgumentException">Thrown when the change is earlier than the creation.</exception>
    internal static (DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt) NormalizeTimestamps(
        DateTimeOffset createdAt,
        DateTimeOffset? updatedAt,
        string paramName)
    {
        var created = createdAt.ToUniversalTime();
        var updated = (updatedAt ?? createdAt).ToUniversalTime();
        return updated < created
            ? throw new ArgumentException("An entity cannot change before it was created.", paramName)
            : (created, updated);
    }
}
