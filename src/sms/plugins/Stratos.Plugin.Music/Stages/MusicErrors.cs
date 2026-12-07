// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Plugin.Music.Stages;

/// <summary>The errors of the music plugin's scan stages. They are kept on the item for the retry, never shown to a client.</summary>
public static class MusicErrors
{
    /// <summary>The track's file could not be read now (the share is away); the stage is retried later.</summary>
    public static Error FileUnreadable { get; } = Error.Unexpected("music.fileUnreadable", "The audio file cannot be read now.");

    /// <summary>MusicBrainz could not be asked now; the stage is retried later.</summary>
    public static Error LookupUnavailable { get; } = Error.Unexpected("music.lookupUnavailable", "MusicBrainz cannot be reached now.");

    /// <summary>LRCLIB could not be asked now; the stage is retried later.</summary>
    public static Error LyricsUnavailable { get; } = Error.Unexpected("music.lyricsUnavailable", "LRCLIB cannot be reached now.");

    /// <summary>The track's root is no longer in its library.</summary>
    public static Error RootMissing { get; } = Error.Unexpected("music.rootMissing", "The track's library root is gone.");
}
