// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.AdminListener;

/// <summary>
/// The <c>Stratos:Admin</c> section: the port of the server administration and the addresses it listens on
/// (DECISIONS.md D-37). Read from the configuration file or the environment only; no API changes it.
/// </summary>
internal sealed class AdminListenerOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Stratos:Admin";

    /// <summary>The default port of the server administration, next to the media port (8790).</summary>
    public const int DefaultHttpPort = 8791;

    /// <summary>Gets or sets the port of the server administration. It must differ from the media port and the plugins' ports.</summary>
    public int HttpPort { get; set; } = DefaultHttpPort;

    /// <summary>
    /// Gets or sets the addresses the administration listens on, such as <c>192.168.1.20</c>. Each must be a
    /// home-network address (private, unique-local, or loopback; shared/CGNAT only with <see cref="TrustCgnatVpn"/>). Empty (the default) means loopback
    /// and every such address of the machine's network interfaces at start-up; never every interface.
    /// </summary>
    public string[] BindAddresses { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the shared address space <c>100.64.0.0/10</c> (Tailscale and other carrier-grade NAT VPNs)
    /// counts as the home network on the administration port. Off by default (D-37 note): a CGNAT
    /// address can also be a stranger behind the internet provider's NAT. When on, such callers are let in and such
    /// interface addresses are listened on. Only the configuration file or the environment sets it; no API can. The media
    /// port keeps its own rule (CGNAT counts as home there).
    /// </summary>
    public bool TrustCgnatVpn { get; set; }

    /// <summary>
    /// Gets or sets whether the server's built-in web admin (<c>/admin</c>) stays on after the first-run setup, on the
    /// administration port only. Off by default: the built-in web admin is for the first run, and the Server Manager
    /// apps or a web admin in its own container do the rest (D-37). Only the configuration file or the environment
    /// switches it on again; no API can.
    /// </summary>
    public bool WebAppEnabled { get; set; }

    /// <summary>
    /// Gets or sets whether the administration may answer callers outside the home network at all: the first of the
    /// three locks of remote administration (D-37). The other two are the switch in the admin app
    /// (<see cref="RemoteAdminSwitch"/>, off by default) and a second factor in the caller's sign-in. Only the
    /// configuration file or the environment sets this one; no API can.
    /// </summary>
    public bool AllowRemote { get; set; }

    /// <summary>Gets or sets more names the admin may not choose as the path of the web admin (SEC-08.4), next to the built-in list.</summary>
    public string[] RefusedPaths { get; set; } = [];
}
