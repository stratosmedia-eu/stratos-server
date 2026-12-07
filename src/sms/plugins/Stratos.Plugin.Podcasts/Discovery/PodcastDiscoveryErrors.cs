// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Plugin.Podcasts.Discovery;

/// <summary>Expected discovery failures; provider bodies and search text never appear in errors.</summary>
public static class PodcastDiscoveryErrors
{
    /// <summary>The query or limit is invalid.</summary>
    public static Error Invalid { get; } = Error.Validation("podcasts.discoveryInvalid", "Search text must be 1 to 200 characters and limit must be 1 to 100.");
    /// <summary>The admin has not enabled the outside directory.</summary>
    public static Error Disabled { get; } = Error.Unprocessable("podcasts.discoveryDisabled", "Podcast directory search is switched off.");
    /// <summary>The server-wide directory request budget is exhausted.</summary>
    public static Error RateLimited { get; } = Error.RateLimited("podcasts.discoveryRateLimited", "Please wait before searching the podcast directory again.");
    /// <summary>The directory or outbound guard could not complete the request.</summary>
    public static Error Unavailable { get; } = Error.Unexpected("podcasts.discoveryUnavailable", "The podcast directory could not be reached or returned an invalid answer.");
}
