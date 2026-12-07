// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Migration.Plex;

/// <summary>How a Plex item was matched to a Stratos item, in the order the matcher tries them.</summary>
public enum PlexMatchRule
{
    /// <summary>No Stratos item fits.</summary>
    Unmatched,

    /// <summary>Several Stratos items fit equally well; the import skips it and the report lists it.</summary>
    Ambiguous,

    /// <summary>Same TMDb, IMDb or TVDB ID.</summary>
    ExternalId,

    /// <summary>The parent matched and the season or episode number is the same.</summary>
    Numbers,

    /// <summary>Same file under the mapped root, same size.</summary>
    PathAndSize,

    /// <summary>Same file under the mapped root, a different size.</summary>
    Path,

    /// <summary>Same file name and size, found without a root mapping.</summary>
    FileNameAndSize,

    /// <summary>A show or season whose episode matched by file.</summary>
    ViaEpisode,
}
