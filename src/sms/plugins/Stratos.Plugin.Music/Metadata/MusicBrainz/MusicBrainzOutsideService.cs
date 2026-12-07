// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.Core.Net;

namespace Stratos.Plugin.Music.Metadata.MusicBrainz;

/// <summary>Tells the admin's "outside services" view about MusicBrainz and the Cover Art Archive (D-25).</summary>
/// <param name="options">The MusicBrainz settings.</param>
internal sealed class MusicBrainzOutsideService(IOptions<MusicBrainzOptions> options) : IOutsideServiceSource
{
    /// <inheritdoc/>
    public IReadOnlyList<OutsideService> Describe()
    {
        var settings = options.Value;
        return
        [
            new OutsideService("musicbrainz", "MusicBrainz", settings.Enabled, OutsideService.HostsOf(settings.BaseUrl, settings.CoverArt ? settings.CoverArtUrl : null))
            {
                PurposeKey = "metadata.musicbrainz",
                Purpose = "Looks up album and artist details and cover art for your music.",
            },
        ];
    }
}
