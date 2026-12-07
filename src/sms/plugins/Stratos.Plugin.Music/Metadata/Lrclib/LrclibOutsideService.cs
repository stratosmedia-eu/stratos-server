// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.Core.Net;

namespace Stratos.Plugin.Music.Metadata.Lrclib;

/// <summary>Tells the admin's "outside services" view about LRCLIB, the synced-lyrics service (off by default, D-25).</summary>
/// <param name="options">The LRCLIB settings.</param>
internal sealed class LrclibOutsideService(IOptions<LrclibOptions> options) : IOutsideServiceSource
{
    /// <inheritdoc/>
    public IReadOnlyList<OutsideService> Describe()
    {
        var settings = options.Value;
        return
        [
            new OutsideService("lrclib", "LRCLIB", settings.Enabled, OutsideService.HostsOf(settings.BaseUrl))
            {
                PurposeKey = "lyrics.lrclib",
                Purpose = "Fetches synced lyrics for your music.",
            },
        ];
    }
}
