// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>
/// The names <c>GET /api/v1/system/capabilities</c> can return (PRAC-01). A client checks for a name, never for a
/// server version: a name that is missing means the feature is not there, whatever the version says.
/// </summary>
/// <remarks>
/// A name is never reused for something else and never changes meaning; a feature that changes incompatibly gets a
/// new name (for example <c>hls.fmp4.v2</c>) next to the old one.
/// </remarks>
public static class CapabilityNames
{
    /// <summary>HLS with fragmented MP4 segments (<c>segment-N.m4s</c>) below <c>/api/v1/items/{id}/stream</c>.</summary>
    public const string HlsFmp4 = "hls.fmp4";

    /// <summary>Text subtitles delivered as WebVTT, converted from SubRip and other formats where needed.</summary>
    public const string SubtitlesWebVtt = "subtitles.webvtt";

    /// <summary>The quality steps the server offers for an item (<c>GET /api/v1/items/{id}/quality-options</c>, UI-IMPL-06).</summary>
    public const string PlaybackQualityOptions = "playback.quality-options";

    /// <summary>Trickplay thumbnails for seeking (<c>/api/v1/items/{id}/trickplay</c>).</summary>
    public const string Trickplay = "trickplay";

    /// <summary>
    /// Device sign-in approved on a phone (<c>/api/v1/auth/device</c>, AUTH-07): a TV shows a code, a signed-in app
    /// approves it.
    /// </summary>
    public const string AuthDevice = "auth.device";

    /// <summary>
    /// The server has an owner account that cannot be deleted and an ownership transfer
    /// (<c>POST /api/v1/accounts/{id}/transfer-ownership</c>, SSM-08.3); <c>AccountDto.IsOwner</c> is set.
    /// </summary>
    public const string AccountsOwner = "accounts.owner";

    /// <summary>
    /// The admin Dashboard's server parts (SSM-10.2) on the administration port: <c>/system/status</c> in full,
    /// <c>/system/resources</c>, <c>/system/bandwidth</c>, <c>/system/activity/history</c> and <c>/system/activity/top</c>.
    /// </summary>
    public const string AdminDashboard = "admin.dashboard";

    /// <summary>The Apps section (<c>/api/v1/apps</c>); only when the admin switched it on.</summary>
    public const string Apps = "apps";

    /// <summary>The Orbit store (<c>/api/v1/store</c>); only when the admin switched it on.</summary>
    public const string Store = "store";
}
