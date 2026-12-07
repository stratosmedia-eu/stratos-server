// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;

namespace Stratos.MediaServer.Network;

/// <summary>Marks a request that came from a trusted proxy; set by <see cref="TrustedProxyMiddleware"/>.</summary>
/// <param name="ProxyAddress">The address of the proxy's connection, before the client's address replaced it.</param>
/// <param name="ClientFound">
/// <c>false</c> when the proxy's header named no client address, so the connection's address is still the proxy's.
/// </param>
internal sealed record ProxiedRequestFeature(IPAddress ProxyAddress, bool ClientFound);
