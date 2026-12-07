// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Video.Metadata.Tmdb;

/// <summary>
/// Settings of the TMDb metadata provider, bound from the <c>Tmdb</c> section of the Video plugin's
/// configuration (<c>Plugins:video:Tmdb</c>; as an environment variable <c>Plugins__video__Tmdb__ApiKey</c>).
/// </summary>
/// <remarks>
/// <para>
/// <b>The key is the user's own</b> (DECISIONS.md D-08): TMDb's standard terms are non-commercial, so the
/// server never ships a key. Without one the provider reports itself unavailable and makes no request.
/// Never log this object or its <see cref="ApiKey"/>.
/// </para>
/// <para>
/// Time values are plain <see cref="TimeSpan"/> strings in configuration (<c>"7.00:00:00"</c> is seven days).
/// </para>
/// </remarks>
public sealed class TmdbOptions
{
    /// <summary>The configuration section below the plugin's own section.</summary>
    public const string SectionName = "Tmdb";

    /// <summary>
    /// The longest TMDb data may be kept: TMDb's terms allow 6 months (VID-R1, §1.C), so the cache stays
    /// well under that. A longer <see cref="CacheLifetime"/> is cut down to this.
    /// </summary>
    public static readonly TimeSpan MaxCacheLifetime = TimeSpan.FromDays(90);

    /// <summary>
    /// Gets the "API Read Access Token" of the user's TMDb account (the long v4 token, sent as a
    /// <c>Bearer</c> header). The short v3 "API Key" is not accepted: it would have to travel in the URL.
    /// </summary>
    public string? ApiKey { get; init; }

    /// <summary>Gets the base address of the TMDb API, with the version and a trailing slash. Must be <c>https</c>.</summary>
    public string BaseUrl { get; init; } = "https://api.themoviedb.org/3/";

    /// <summary>Gets the base address of TMDb's image server, with a trailing slash. Must be <c>https</c>.</summary>
    public string ImageBaseUrl { get; init; } = "https://image.tmdb.org/t/p/";

    /// <summary>
    /// Gets how long a response is kept in memory before it is asked for again. The default is 7 days;
    /// anything above <see cref="MaxCacheLifetime"/> counts as that.
    /// </summary>
    public TimeSpan CacheLifetime { get; init; } = TimeSpan.FromDays(7);

    /// <summary>Gets how long "TMDb does not know this" is remembered. The default is 1 day.</summary>
    public TimeSpan NotFoundCacheLifetime { get; init; } = TimeSpan.FromDays(1);

    /// <summary>Gets how many responses the cache holds at most; the oldest go first. The default is 5000.</summary>
    public int CacheMaxEntries { get; init; } = 5000;

    /// <summary>
    /// Gets how many requests per second are sent at most (a token bucket, so a short burst of this size
    /// is allowed). TMDb tolerates about 40 to 50; the default is 20.
    /// </summary>
    public int RequestsPerSecond { get; init; } = 20;

    /// <summary>Gets how often a failed request (429, 5xx, network error) is repeated. The default is 3.</summary>
    public int MaxRetries { get; init; } = 3;

    /// <summary>Gets the first pause between retries; later ones double. A <c>Retry-After</c> header wins. The default is 1 second.</summary>
    public TimeSpan RetryBaseDelay { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Gets the longest one attempt may take. The default is 10 seconds.</summary>
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets the longest a lookup may take with all retries and pauses, including a long <c>Retry-After</c>.
    /// The default is 60 seconds.
    /// </summary>
    public TimeSpan TotalTimeout { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>Gets how long all requests are held back after TMDb rejected the key (401). The default is 10 minutes.</summary>
    public TimeSpan KeyRejectedPause { get; init; } = TimeSpan.FromMinutes(10);
}
