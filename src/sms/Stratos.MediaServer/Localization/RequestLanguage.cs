// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;

namespace Stratos.MediaServer.Localization;

/// <summary>Picks the language of a response from the <c>Accept-Language</c> header and the languages the server has strings for.</summary>
internal static class RequestLanguage
{
    /// <summary>Chooses a language.</summary>
    /// <param name="header">The header value, such as <c>hr-HR,hr;q=0.9,en;q=0.8</c>; may be <c>null</c> or nonsense.</param>
    /// <param name="supported">The tags the server has strings for.</param>
    /// <returns>
    /// The first language the person prefers that the server has, by exact tag or by its primary language
    /// (<c>pt</c> finds <c>pt-BR</c>, <c>hr-HR</c> finds <c>hr</c>); <see cref="MessageCatalogue.Source"/> when none matches.
    /// </returns>
    public static string Choose(string? header, IReadOnlyCollection<string> supported)
    {
        ArgumentNullException.ThrowIfNull(supported);
        if (string.IsNullOrWhiteSpace(header))
        {
            return MessageCatalogue.Source;
        }

        foreach (var tag in Parse(header))
        {
            var exact = supported.FirstOrDefault(each => each.Equals(tag, StringComparison.OrdinalIgnoreCase));
            if (exact is not null)
            {
                return exact;
            }

            var primary = tag.Split('-')[0];
            var byPrimary = supported.FirstOrDefault(each => each.Equals(primary, StringComparison.OrdinalIgnoreCase))
                ?? supported.FirstOrDefault(each => each.Split('-')[0].Equals(primary, StringComparison.OrdinalIgnoreCase));
            if (byPrimary is not null)
            {
                return byPrimary;
            }
        }

        return MessageCatalogue.Source;
    }

    private static IEnumerable<string> Parse(string header) =>
        header.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(item =>
            {
                var parts = item.Split(';', 2, StringSplitOptions.TrimEntries);
                var quality = 1.0;
                if (parts.Length == 2 && parts[1].StartsWith("q=", StringComparison.OrdinalIgnoreCase)
                    && !double.TryParse(parts[1][2..], NumberStyles.Float, CultureInfo.InvariantCulture, out quality))
                {
                    quality = 0;
                }

                return (Tag: parts[0], Quality: quality);
            })
            .Where(entry => entry.Quality > 0 && entry.Tag != "*" && entry.Tag.Length > 0)
            .OrderByDescending(entry => entry.Quality)
            .Select(entry => entry.Tag);
}
