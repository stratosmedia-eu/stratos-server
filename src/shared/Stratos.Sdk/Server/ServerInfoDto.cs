// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>
/// Who a server is. Returned by <c>GET /api/v1/system/info</c> without authentication, so clients
/// can identify a server before signing in.
/// </summary>
/// <param name="Id">The server's stable identifier. It survives restarts, renames, and address changes.</param>
/// <param name="Name">The name the owner gave the server.</param>
/// <param name="Version">The server's version, as a semantic version string.</param>
/// <param name="PublicKey">
/// The server's Ed25519 public key: the 32 raw bytes, base64url-encoded without padding. Access
/// tokens and stream tokens are signed with the matching private key.
/// </param>
/// <param name="SetupRequired">
/// <c>true</c> while the server has no account and waits for its first-run setup (<c>/api/v1/setup</c>). Omitted
/// once it is set up; the setup endpoints answer 404 from then on.
/// </param>
/// <param name="LocalUrls">
/// The server's addresses on the home network, such as <c>http://192.168.1.20:8790</c>. Only sent to a caller on that
/// network; omitted otherwise and when the server listens on loopback only. Clients try these first.
/// </param>
/// <param name="ExternalUrls">
/// The addresses the owner configured for reaching the server from outside, such as <c>https://media.example.org</c>,
/// without a trailing slash. Omitted when none is configured. Clients try these after the local ones.
/// </param>
/// <param name="SourceUrl">
/// Where the source code of this exact build can be had (the AGPL-3.0 source offer): the repository at the version tag or
/// commit the server was built from, or the address the owner of a modified build set. Omitted when unknown.
/// </param>
public sealed record ServerInfoDto(
    Guid Id,
    string Name,
    string Version,
    string PublicKey,
    bool? SetupRequired = null,
    IReadOnlyList<string>? LocalUrls = null,
    IReadOnlyList<string>? ExternalUrls = null,
    string? SourceUrl = null);
