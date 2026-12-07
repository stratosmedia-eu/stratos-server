// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Metadata.MusicBrainz;

/// <summary>
/// Settings of the MusicBrainz lookups and the Cover Art Archive (MUS-03), section <c>Plugins:music:MusicBrainz</c>.
/// MusicBrainz needs no key; its rules are one request per second and a User-Agent that names the application and a
/// way to reach whoever runs it.
/// </summary>
public sealed class MusicBrainzOptions
{
    /// <summary>The configuration section, below the plugin's own.</summary>
    public const string SectionName = "MusicBrainz";

    /// <summary>Gets a value indicating whether lookups are made at all. On by default: the data is CC0 and needs no key.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Gets a value indicating whether album covers are taken from the Cover Art Archive when the files have none.</summary>
    public bool CoverArt { get; init; } = true;

    /// <summary>Gets the web service's address, ending in <c>/ws/2/</c>.</summary>
    public string BaseUrl { get; init; } = "https://musicbrainz.org/ws/2/";

    /// <summary>Gets the Cover Art Archive's address.</summary>
    public string CoverArtUrl { get; init; } = "https://coverartarchive.org/";

    /// <summary>
    /// Gets how MusicBrainz can reach whoever runs this server, put into the User-Agent as MusicBrainz asks: an e-mail
    /// address or a web page. Defaults to the project's page; a server admin may put their own.
    /// </summary>
    public string Contact { get; init; } = "https://github.com/stratosmedia-eu/Stratos";

    /// <summary>Gets the least time between two requests; MusicBrainz allows one per second.</summary>
    public TimeSpan MinRequestInterval { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Gets the lowest search score (0 to 100) a release must have to be taken.</summary>
    public int MinScore { get; init; } = 90;

    /// <summary>Gets how long an answer is kept in memory.</summary>
    public TimeSpan CacheLifetime { get; init; } = TimeSpan.FromDays(7);

    /// <summary>Gets how long "nothing found" is kept in memory.</summary>
    public TimeSpan NotFoundCacheLifetime { get; init; } = TimeSpan.FromDays(1);

    /// <summary>Gets the most answers kept in memory.</summary>
    public int CacheMaxEntries { get; init; } = 5000;

    /// <summary>Gets how often a failed request is tried again (429, 5xx), honouring Retry-After.</summary>
    public int MaxRetries { get; init; } = 3;

    /// <summary>Gets the first wait before a retry; it doubles each time.</summary>
    public TimeSpan RetryBaseDelay { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Gets the limit for one attempt.</summary>
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>Gets the limit for a lookup with its retries and waits.</summary>
    public TimeSpan TotalTimeout { get; init; } = TimeSpan.FromSeconds(90);
}
