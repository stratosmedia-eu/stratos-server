// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Music;

/// <summary>What an artist did on a track. Serialized and stored as camelCase text (<c>composer</c>).</summary>
/// <remarks>
/// The classical roles (composer, conductor, performer) are roles, not text in the title, so a symphony can be found
/// under its composer and its conductor alike (MUS-01.2).
/// </remarks>
[JsonConverter(typeof(CamelCaseEnumConverter<ArtistRole>))]
public enum ArtistRole
{
    /// <summary>The credited track artist (<c>ARTIST</c>/<c>ARTISTS</c> tags); in pop music the only role.</summary>
    Artist,

    /// <summary>Wrote the music.</summary>
    Composer,

    /// <summary>Conducted the recording.</summary>
    Conductor,

    /// <summary>A soloist, orchestra, or ensemble on the recording.</summary>
    Performer,

    /// <summary>Wrote the words.</summary>
    Lyricist,

    /// <summary>Arranged the music.</summary>
    Arranger,

    /// <summary>Remixed the track.</summary>
    Remixer,
}
