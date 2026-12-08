// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Items.Queries;

/// <summary>One external provider and its exact identifier for filtering a list of items.</summary>
/// <param name="Provider">The lowercase key used by <see cref="ExternalIds"/>.</param>
/// <param name="Value">The provider's identifier.</param>
public sealed record BrowseProviderId(string Provider, string Value)
{
    /// <summary>Parses a provider-qualified identifier in the form <c>tmdb.123</c> or <c>musicbrainz.release=123</c>.</summary>
    /// <param name="input">The filter entry.</param>
    /// <returns>The pair, or null when the entry is invalid.</returns>
    public static BrowseProviderId? Parse(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var equals = input.IndexOf('=', StringComparison.Ordinal);
        var separator = equals >= 0 ? equals : input.IndexOf('.', StringComparison.Ordinal);
        if (separator <= 0 || separator == input.Length - 1)
        {
            return null;
        }

        var provider = input[..separator].ToLowerInvariant();
        var parsed = ExternalIds.Create([new(provider, input[(separator + 1)..])]);
        return parsed.IsSuccess && parsed.Value.Get(provider) is { } value ? new BrowseProviderId(provider, value) : null;
    }
}
