// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Network;

/// <summary>The <c>Stratos:Network</c> section: trusted reverse proxies and the addresses clients reach the server at.</summary>
internal sealed class NetworkOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Stratos:Network";

    /// <summary>
    /// Gets or sets the reverse proxies whose forwarding headers the server believes: addresses such as
    /// <c>127.0.0.1</c> or networks such as <c>172.18.0.0/16</c>. Empty (the default) trusts no one, loopback
    /// included. A request from a listed proxy is never "from the server's own machine".
    /// </summary>
    public string[] TrustedProxies { get; set; } = [];

    /// <summary>
    /// Gets or sets which forwarding header a trusted proxy sends: <see cref="ForwardedHeader.XForwarded"/> (the
    /// default) or <see cref="ForwardedHeader.Forwarded"/>. The other one is ignored, because a proxy passes on a
    /// header it does not set itself, and a client could fill that one with anything.
    /// </summary>
    public ForwardedHeader ForwardedHeader { get; set; } = ForwardedHeader.XForwarded;

    /// <summary>
    /// Gets or sets the addresses clients reach the server at from outside the home network, for example
    /// <c>https://media.example.org</c>. Reported by <c>/api/v1/system/info</c>; clients try the local addresses first.
    /// </summary>
    public string[] ExternalUrls { get; set; } = [];
}
