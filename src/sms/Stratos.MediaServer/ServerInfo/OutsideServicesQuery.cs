// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Net;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.ServerInfo;

/// <summary>Answers <c>GET /api/v1/system/outside-services</c> (D-25): every outside service the server is set up to contact.</summary>
/// <param name="sources">The parts of the server that contact outside services.</param>
internal sealed class OutsideServicesQuery(IEnumerable<IOutsideServiceSource> sources)
{
    /// <summary>Lists the services of every source, switched-on ones first, then by name.</summary>
    /// <returns>The services.</returns>
    public IReadOnlyList<OutsideServiceDto> Get() =>
    [
        .. sources
            .SelectMany(source => source.Describe())
            .OrderByDescending(service => service.Enabled)
            .ThenBy(service => service.Name, StringComparer.OrdinalIgnoreCase)
            .Select(service => new OutsideServiceDto(service.Key, service.Name, service.Enabled, service.Hosts)
            {
                PurposeKey = service.PurposeKey,
                Purpose = service.Purpose,
            }),
    ];
}
