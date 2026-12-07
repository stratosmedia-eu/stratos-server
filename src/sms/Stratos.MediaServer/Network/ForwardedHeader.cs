// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Network;

/// <summary>The forwarding headers the server reads from a trusted proxy.</summary>
internal enum ForwardedHeader
{
    /// <summary><c>X-Forwarded-For</c>, <c>X-Forwarded-Proto</c> and <c>X-Forwarded-Host</c>: what Caddy, nginx, Traefik and Cloudflare send.</summary>
    XForwarded,

    /// <summary>The standard <c>Forwarded</c> header (RFC 7239), with its <c>for</c>, <c>proto</c> and <c>host</c> parameters.</summary>
    Forwarded,
}
