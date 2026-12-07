// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.Core.Net;

namespace Stratos.Plugin.Video.Metadata.Tmdb;

/// <summary>Tells the admin's "outside services" view about TMDb: contacted only when an API key is set (D-25).</summary>
/// <param name="options">The TMDb settings.</param>
/// <param name="client">The TMDb client, which knows whether a key is set in the settings or the configuration.</param>
internal sealed class TmdbOutsideService(IOptions<TmdbOptions> options, TmdbClient client) : IOutsideServiceSource
{
    /// <inheritdoc/>
    public IReadOnlyList<OutsideService> Describe()
    {
        var settings = options.Value;
        return
        [
            new OutsideService("tmdb", "TMDb", client.HasKey, OutsideService.HostsOf(settings.BaseUrl, settings.ImageBaseUrl))
            {
                PurposeKey = "metadata.tmdb",
                Purpose = "Looks up descriptions, cast and artwork for films and series. Needs your TMDb key.",
            },
        ];
    }
}
