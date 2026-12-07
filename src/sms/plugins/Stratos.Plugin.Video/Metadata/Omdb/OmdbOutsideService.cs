// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.Core.Net;

namespace Stratos.Plugin.Video.Metadata.Omdb;

/// <summary>Tells the admin's "outside services" view about OMDb: contacted only when a key is stored (D-25).</summary>
/// <param name="options">The OMDb settings.</param>
/// <param name="client">The OMDb client, which knows whether a key is stored.</param>
internal sealed class OmdbOutsideService(IOptions<OmdbOptions> options, OmdbClient client) : IOutsideServiceSource
{
    /// <inheritdoc/>
    public IReadOnlyList<OutsideService> Describe() =>
    [
        new OutsideService("omdb", "OMDb", client.HasKey, OutsideService.HostsOf(options.Value.BaseUrl))
        {
            PurposeKey = "metadata.omdb",
            Purpose = "Looks up IMDb, Rotten Tomatoes and Metacritic ratings for films. Needs your OMDb key.",
        },
    ];
}
