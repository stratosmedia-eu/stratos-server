// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Podcasts;

/// <summary>A directory search. The text is sent to the configured outside service only when the admin enabled it.</summary>
/// <param name="Query">The search text, 1 to 200 characters.</param>
/// <param name="Limit">The maximum results, 1 to 100.</param>
public sealed record PodcastDiscoveryRequest(string Query, int Limit = 20);

/// <summary>A directory match, not a subscription or a claim that the server has downloaded anything.</summary>
/// <param name="Title">The show's title.</param>
/// <param name="Author">The publisher's name when present.</param>
/// <param name="FeedUrl">The publisher's feed; later fetches still require the outbound guard.</param>
/// <param name="DirectoryUrl">The show's page in the directory.</param>
public sealed record PodcastDiscoveryEntry(string Title, string FeedUrl, string? Author = null, string? DirectoryUrl = null);

/// <summary>A bounded directory search result.</summary>
/// <param name="Provider">The directory identifier.</param>
/// <param name="Items">The matches in directory order.</param>
public sealed record PodcastDiscoveryResponse(string Provider, IReadOnlyList<PodcastDiscoveryEntry> Items);
