// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Podcasts.Model;

/// <summary>What kind of episode a feed says an episode is (<c>itunes:episodeType</c>). Stored in lower case.</summary>
public enum EpisodeType
{
    /// <summary>A regular episode.</summary>
    Full,

    /// <summary>A trailer for the show or a season.</summary>
    Trailer,

    /// <summary>Extra material.</summary>
    Bonus,
}
