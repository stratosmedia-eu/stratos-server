// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.Core.Server;
using Stratos.MediaServer.Identity;
using Stratos.MediaServer.Network;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.ServerInfo;

/// <summary>Answers <c>GET /api/v1/system/info</c>: a read model, no domain entities.</summary>
/// <param name="server">What the server says about itself.</param>
/// <param name="identity">The identity of this server, for its public key.</param>
/// <param name="localUrls">The server's addresses on the home network.</param>
/// <param name="network">The network options, for the external addresses.</param>
/// <param name="source">Where the source of this build is.</param>
internal sealed class ServerInfoQuery(IServerDescription server, IServerIdentity identity, LocalUrls localUrls, IOptions<NetworkOptions> network, SourceOffer source)
{
    /// <summary>Gets the information about this server.</summary>
    /// <param name="includeLocalUrls">
    /// Whether to list the addresses on the home network. Only for a caller on that network: to anyone else they
    /// are of no use and describe the inside of the network.
    /// </param>
    /// <returns>The server's id, name, version, public key, and the addresses it can be reached at.</returns>
    public ServerInfoDto Get(bool includeLocalUrls)
    {
        var local = includeLocalUrls ? localUrls.Get() : [];
        var external = network.Value.ExternalUrls.Select(url => url.Trim().TrimEnd('/')).ToArray();
        return new(
            server.Id,
            server.Name,
            server.Version,
            identity.PublicKey,
            LocalUrls: local.Count > 0 ? local : null,
            ExternalUrls: external.Length > 0 ? external : null,
            SourceUrl: source.Url);
    }
}
