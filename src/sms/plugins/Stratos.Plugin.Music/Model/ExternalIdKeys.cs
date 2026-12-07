// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Model;

/// <summary>
/// The external ID keys music items carry (GLOSSARY: external ID), so clients recognize the same album or recording on
/// several servers (D-14). The plugin's tables keep the same IDs for its own queries.
/// </summary>
public static class ExternalIdKeys
{
    /// <summary>The MusicBrainz release of an album.</summary>
    public const string Release = "musicbrainz.release";

    /// <summary>The MusicBrainz release group of an album.</summary>
    public const string ReleaseGroup = "musicbrainz.releasegroup";

    /// <summary>The MusicBrainz recording of a track.</summary>
    public const string Recording = "musicbrainz.recording";
}
