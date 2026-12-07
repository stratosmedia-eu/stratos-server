// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.JellyfinCompat;

/// <summary>Settings of the Jellyfin-compatible API (<c>Plugins:jellyfin_compat</c>).</summary>
public sealed class JellyfinCompatOptions
{
    /// <summary>The port Jellyfin's own server listens on, which its clients assume.</summary>
    public const int DefaultHttpPort = 8096;

    /// <summary>The product name Jellyfin's own server reports.</summary>
    public const string JellyfinProductName = "Jellyfin Server";

    /// <summary>
    /// Gets or sets the port of the Jellyfin-compatible API. It is a port of its own (DECISIONS.md D-04): the
    /// compat routes answer only there, and nothing of the native API does. When the server's addresses are
    /// configured the ASP.NET Core way (<c>urls</c>, <c>Kestrel:Endpoints</c>), this port has to be among them.
    /// </summary>
    public int HttpPort { get; set; } = DefaultHttpPort;

    /// <summary>
    /// Gets or sets the product name in the system information. Several Jellyfin clients (the Android TV app
    /// through the Jellyfin Kotlin SDK) refuse a server whose product name is not exactly
    /// <see cref="JellyfinProductName"/>, so that is the default. The server name stays the admin's own.
    /// </summary>
    public string ProductName { get; set; } = JellyfinProductName;

    /// <summary>
    /// Gets or sets the address clients are told to use, for example <c>https://media.example.org</c>. Needed
    /// when the server runs in a container or behind a reverse proxy, where it cannot know its outside
    /// address. Without it the address is taken from the request, or from the network interface for discovery.
    /// </summary>
    public string? PublishedUrl { get; set; }

    /// <summary>Gets the settings of the LAN discovery responder.</summary>
    public JellyfinDiscoveryOptions Discovery { get; } = new();

    /// <summary>
    /// Gets or sets whether the compat port serves the webOS probe page (<c>Plugins:jellyfin_compat:WebOsProbe</c>): a
    /// test tool for the owner's TV, off by default. When it is on, the server logs a warning at every start.
    /// </summary>
    /// <remarks>
    /// With the switch off, the probe routes do not exist and answer 404 like any other unknown route.
    /// </remarks>
    public bool WebOsProbe { get; set; }

    /// <summary>
    /// Gets or sets whether the compat port serves <c>/Items/{id}/Images/{type}</c> by identifier alone, without a sign-in and
    /// without a <c>tag</c>, like Jellyfin (CAPI-10). A transition rule for the Moonfin forks while they still use this port;
    /// switched off and removed with CAPI-15 once they use the native API. Only items of libraries every account may see
    /// are served this way (never private home-video libraries, libraries limited to some accounts, or collections); the tag rule is unchanged.
    /// </summary>
    public bool ImagesByIdEnabled { get; set; } = true;

    /// <summary>Tells whether the settings can be used.</summary>
    /// <returns><c>true</c> when the product name is set, the port is a TCP port, the published address is absent or an absolute http(s) URL, and the port is a UDP port.</returns>
    public bool IsValid() =>
        !string.IsNullOrWhiteSpace(ProductName)
        && HttpPort is >= 1 and <= 65535
        && (PublishedUrl is null || IsHttpUrl(PublishedUrl))
        && Discovery.Port is >= 0 and <= 65535;

    private static bool IsHttpUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && string.IsNullOrEmpty(uri.UserInfo);
}
