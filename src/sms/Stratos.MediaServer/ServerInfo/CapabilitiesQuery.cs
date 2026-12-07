// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Jobs.Backfill;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Security;
using Stratos.Plugin.JellyfinCompat;
using Stratos.Plugin.Music.Metadata.Lrclib;
using Stratos.Plugin.Music.Metadata.MusicBrainz;
using Stratos.Plugin.Podcasts;
using Stratos.Plugin.Podcasts.Discovery;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.ServerInfo;

/// <summary>Answers <c>GET /api/v1/system/capabilities</c> (PRAC-01): the names of the features that are on.</summary>
/// <param name="apps">The Apps switch.</param>
/// <param name="orbit">The Orbit store switch.</param>
internal sealed class CapabilitiesQuery(AppsOptions apps, OrbitOptions orbit)
{
    /// <summary>The capabilities every server of this build has.</summary>
    internal static readonly IReadOnlyList<string> Always =
    [
        CapabilityNames.AccountsOwner,
        CapabilityNames.AdminDashboard,
        CapabilityNames.AuthDevice,
        CapabilityNames.HlsFmp4,
        CapabilityNames.PlaybackQualityOptions,
        CapabilityNames.SubtitlesWebVtt,
        CapabilityNames.Trickplay,
    ];

    /// <summary>
    /// Every configuration switch of the server and the built-in plugins (an options class with a <c>bool</c> property
    /// named <c>Enabled</c> or <c>…Enabled</c>) and the capability it turns on, or <c>null</c> for a switch a client
    /// cannot notice (an outside service or a background job). A test fails for a switch missing here.
    /// </summary>
    internal static readonly IReadOnlyDictionary<Type, string?> FeatureFlags = new Dictionary<Type, string?>
    {
        [typeof(AppsOptions)] = CapabilityNames.Apps,
        [typeof(OrbitOptions)] = CapabilityNames.Store,
        [typeof(MdnsOptions)] = null,
        [typeof(JellyfinDiscoveryOptions)] = null,
        [typeof(MusicBrainzOptions)] = null,
        [typeof(LrclibOptions)] = null,
        [typeof(PodcastOptions)] = null,
        [typeof(PodcastDiscoveryOptions)] = null,
        [typeof(AnalysisBackfillOptions)] = null,

        // The status page counts (D-30): an admin's privacy switch, clients cannot notice it.
        [typeof(StatusOptions)] = null,

        // Scanner traps and temporary blocks (SEC-08): a server-side defence, clients cannot notice it.
        [typeof(ScannerOptions)] = null,

        // The built-in web admin after setup: on the administration port only, never shown to clients (D-37).
        [typeof(AdminListenerOptions)] = null,

        // The built-in web client at /web (D-44): a browser notices a page, an API client does not.
        [typeof(WebOptions)] = null,

        // The store links of the setup landing page (AUTH-08.4): a page for a person with a phone, not for API clients.
        [typeof(SetupPageOptions)] = null,

        // Compat images by identifier during the transition (CAPI-10): clients cannot notice it.
        [typeof(JellyfinCompatOptions)] = null,
    };

    /// <summary>Lists the capabilities that are on, sorted by name.</summary>
    /// <returns>The capabilities document.</returns>
    public CapabilitiesDto Get()
    {
        var names = new List<string>(Always);
        if (apps.Enabled)
        {
            names.Add(CapabilityNames.Apps);
        }

        if (orbit.Enabled)
        {
            names.Add(CapabilityNames.Store);
        }

        names.Sort(StringComparer.Ordinal);
        return new CapabilitiesDto(names);
    }
}
