// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.ExternalRatings;

/// <summary>The stored and API names of the external rating sources, and the scale each one uses.</summary>
public static class ExternalRatingSources
{
    /// <summary>Gets the top of the scale a source uses.</summary>
    /// <param name="source">The source.</param>
    /// <returns>10 for TMDb and IMDb; 100 for Rotten Tomatoes and Metacritic.</returns>
    public static double ScaleOf(ExternalRatingSource source) => source switch
    {
        ExternalRatingSource.Tmdb or ExternalRatingSource.Imdb => 10,
        ExternalRatingSource.RottenTomatoesCritics or ExternalRatingSource.RottenTomatoesAudience or ExternalRatingSource.Metacritic => 100,
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, "Unknown external rating source."),
    };

    /// <summary>Gets the stored and API name of a source.</summary>
    /// <param name="source">The source.</param>
    /// <returns>The name, for example <c>rotten_tomatoes_critics</c>.</returns>
    public static string ToText(ExternalRatingSource source) => source switch
    {
        ExternalRatingSource.Tmdb => "tmdb",
        ExternalRatingSource.Imdb => "imdb",
        ExternalRatingSource.RottenTomatoesCritics => "rotten_tomatoes_critics",
        ExternalRatingSource.RottenTomatoesAudience => "rotten_tomatoes_audience",
        ExternalRatingSource.Metacritic => "metacritic",
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, "Unknown external rating source."),
    };

    /// <summary>Reads a source from its name.</summary>
    /// <param name="text">The name, as stored.</param>
    /// <param name="source">The source, when the name is one.</param>
    /// <returns><c>true</c> when the name is a known source.</returns>
    public static bool TryParse(string text, out ExternalRatingSource source)
    {
        foreach (var candidate in Enum.GetValues<ExternalRatingSource>())
        {
            if (string.Equals(ToText(candidate), text, StringComparison.Ordinal))
            {
                source = candidate;
                return true;
            }
        }

        source = default;
        return false;
    }
}
