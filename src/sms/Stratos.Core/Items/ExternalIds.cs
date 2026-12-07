// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Frozen;
using Stratos.Core.Results;

namespace Stratos.Core.Items;

/// <summary>
/// The identifiers of an item at outside services, by provider key (<c>tmdb</c>, <c>imdb</c>,
/// <c>musicbrainz</c>). Clients use them to recognize the same title on several servers (DECISIONS.md D-14).
/// </summary>
/// <remarks>Two instances are equal when they hold the same providers with the same values.</remarks>
public sealed record ExternalIds
{
    /// <summary>The largest number of characters in a provider key.</summary>
    public const int MaxProviderLength = 32;

    /// <summary>The largest number of characters in an identifier value.</summary>
    public const int MaxValueLength = 256;

    private ExternalIds(FrozenDictionary<string, string> values) => Values = values;

    /// <summary>Gets the instance without any identifier.</summary>
    public static ExternalIds Empty { get; } = new(FrozenDictionary<string, string>.Empty);

    /// <summary>Gets the identifiers by provider key.</summary>
    public IReadOnlyDictionary<string, string> Values { get; }

    /// <summary>Creates a set of external IDs.</summary>
    /// <param name="values">
    /// Provider key and identifier pairs. A key starts with a lower-case ASCII letter and continues with
    /// lower-case letters, digits, <c>.</c>, <c>-</c>, or <c>_</c>. Surrounding white space of a value is removed.
    /// </param>
    /// <returns>The set (<see cref="Empty"/> for no pairs), or <see cref="MediaItemErrors.ExternalIdInvalid"/>.</returns>
    public static Result<ExternalIds> Create(IEnumerable<KeyValuePair<string, string>>? values)
    {
        var valid = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (provider, value) in values ?? [])
        {
            var validValue = DomainRules.NormalizeText(value, MaxValueLength);
            if (!IsValidProvider(provider) || validValue is null || !valid.TryAdd(provider, validValue))
            {
                return MediaItemErrors.ExternalIdInvalid;
            }
        }

        return valid.Count == 0 ? Empty : new ExternalIds(valid.ToFrozenDictionary(StringComparer.Ordinal));
    }

    /// <summary>Gets the identifier at one provider.</summary>
    /// <param name="provider">The provider key (<c>tmdb</c>).</param>
    /// <returns>The identifier, or <c>null</c> when the item has none at this provider.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="provider"/> is <c>null</c>.</exception>
    public string? Get(string provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        return Values.TryGetValue(provider, out var value) ? value : null;
    }

    /// <summary>Compares two sets by content.</summary>
    /// <param name="other">The set to compare with.</param>
    /// <returns><c>true</c> when both hold the same providers with the same values.</returns>
    public bool Equals(ExternalIds? other) =>
        other is not null
        && other.Values.Count == Values.Count
        && Values.All(pair => other.Values.TryGetValue(pair.Key, out var value) && string.Equals(pair.Value, value, StringComparison.Ordinal));

    /// <summary>Gets a hash code that does not depend on the order of the providers.</summary>
    /// <returns>The hash code.</returns>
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

    private static bool IsValidProvider(string? provider) =>
        provider is { Length: > 0 and <= MaxProviderLength }
        && char.IsAsciiLetterLower(provider[0])
        && provider.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character is '.' or '-' or '_');
}
