// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Metadata.Lrclib;

/// <summary>
/// Settings of the LRCLIB lyrics lookups (MUS-05), section <c>Plugins:music:Lrclib</c>. Off by default: no request
/// leaves the server until the server admin switches it on. LRCLIB needs no key, only a User-Agent that names the client.
/// </summary>
public sealed class LrclibOptions
{
    /// <summary>The configuration section, below the plugin's own.</summary>
    public const string SectionName = "Lrclib";

    /// <summary>Gets a value indicating whether LRCLIB is asked for tracks without lyrics of their own.</summary>
    public bool Enabled { get; init; }

    /// <summary>Gets the service's address.</summary>
    public string BaseUrl { get; init; } = "https://lrclib.net/";

    /// <summary>Gets the contact put into the User-Agent, as LRCLIB asks.</summary>
    public string Contact { get; init; } = "https://github.com/stratosmedia-eu/Stratos";

    /// <summary>Gets the least time between two requests (LRCLIB asks for fair use, without a number).</summary>
    public TimeSpan MinRequestInterval { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>Gets how long "no lyrics" is believed before LRCLIB is asked again (new lyrics are added every day).</summary>
    public TimeSpan NotFoundRecheck { get; init; } = TimeSpan.FromDays(30);

    /// <summary>Gets how often a failed request is tried again (429, 5xx), honouring Retry-After.</summary>
    public int MaxRetries { get; init; } = 2;

    /// <summary>Gets the first wait before a retry; it doubles each time.</summary>
    public TimeSpan RetryBaseDelay { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Gets the limit for one attempt.</summary>
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>Gets the limit for a lookup with its retries and waits.</summary>
    public TimeSpan TotalTimeout { get; init; } = TimeSpan.FromSeconds(60);
}
