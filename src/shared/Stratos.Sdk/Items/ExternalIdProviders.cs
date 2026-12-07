// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Items;

/// <summary>
/// The provider keys the SDK knows for <see cref="ExternalIdsDto"/>. Metadata plugins may add others;
/// a key is lowercase ASCII letters and digits.
/// </summary>
public static class ExternalIdProviders
{
    /// <summary>The Movie Database. Movie and series identifiers are separate number ranges, so compare them per item kind.</summary>
    public const string Tmdb = "tmdb";

    /// <summary>IMDb, for example <c>tt0133093</c>.</summary>
    public const string Imdb = "imdb";

    /// <summary>TheTVDB.</summary>
    public const string Tvdb = "tvdb";
}
