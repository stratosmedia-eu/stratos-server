// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Frozen;
using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Items;

/// <summary>
/// The identifiers an item has at external metadata providers, keyed by provider
/// (<c>{"tmdb":"603","imdb":"tt0133093"}</c>).
/// </summary>
/// <remarks>
/// <para>
/// A client that can reach several servers shows each title once by matching these identifiers
/// (DECISIONS.md D-14). Items that share no identifier are not merged.
/// </para>
/// <para>
/// The set of providers is open: metadata plugins add their own keys, so this is a map and not a
/// fixed list of properties. <see cref="ExternalIdProviders"/> names the keys the SDK knows.
/// Serialized to JSON as a flat object. Two values are equal when they hold the same pairs.
/// </para>
/// </remarks>
[JsonConverter(typeof(ExternalIdsJsonConverter))]
public sealed record ExternalIdsDto
{
    /// <summary>Creates the identifiers from provider and identifier pairs.</summary>
    /// <param name="values">The identifier per provider key. It is copied.</param>
    public ExternalIdsDto(IEnumerable<KeyValuePair<string, string>> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        Values = values.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <summary>An item with no external identifiers.</summary>
    public static ExternalIdsDto Empty { get; } = new([]);

    /// <summary>The identifier per provider key. Keys are case-sensitive.</summary>
    public IReadOnlyDictionary<string, string> Values { get; }

    /// <summary>The identifier at The Movie Database, if any.</summary>
    public string? Tmdb => Get(ExternalIdProviders.Tmdb);

    /// <summary>The identifier at IMDb, if any.</summary>
    public string? Imdb => Get(ExternalIdProviders.Imdb);

    /// <summary>The identifier at TheTVDB, if any.</summary>
    public string? Tvdb => Get(ExternalIdProviders.Tvdb);

    /// <summary>Gets the identifier at one provider.</summary>
    /// <param name="provider">The provider key, for example <see cref="ExternalIdProviders.Tmdb"/>.</param>
    /// <returns>The identifier, or <c>null</c> when the item has none at that provider.</returns>
    public string? Get(string provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        return Values.TryGetValue(provider, out var value) ? value : null;
    }

    /// <summary>Compares the provider and identifier pairs of two values.</summary>
    /// <param name="other">The value to compare with.</param>
    /// <returns><c>true</c> when both hold exactly the same pairs; otherwise <c>false</c>.</returns>
    public bool Equals(ExternalIdsDto? other)
    {
        if (other is null || other.Values.Count != Values.Count)
        {
            return false;
        }

        foreach (var (provider, value) in Values)
        {
            if (!other.Values.TryGetValue(provider, out var otherValue) || !string.Equals(value, otherValue, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Returns a hash code that does not depend on the order of the pairs.</summary>
    /// <returns>A hash code of all provider and identifier pairs.</returns>
    public override int GetHashCode()
    {
        var hash = 0;
        foreach (var (provider, value) in Values)
        {
            hash ^= HashCode.Combine(
                string.GetHashCode(provider, StringComparison.Ordinal),
                string.GetHashCode(value, StringComparison.Ordinal));
        }

        return hash;
    }
}
