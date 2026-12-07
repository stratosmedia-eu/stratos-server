// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk;

/// <summary>
/// The kinds of media Stratos manages: the six of v1 and photos, the seventh (after v1, PHOTO). Every library and every
/// media item has exactly one.
/// </summary>
/// <remarks>
/// Serialized to JSON as a camelCase string (<c>"video"</c>, <c>"audiobook"</c>), never as a number.
/// The numeric values are not part of the contract; new members are only ever appended.
/// </remarks>
[JsonConverter(typeof(CamelCaseEnumConverter<MediaType>))]
public enum MediaType
{
    /// <summary>Movies, TV series, and anime.</summary>
    Video,

    /// <summary>Music: artists, albums, and tracks.</summary>
    Music,

    /// <summary>Audiobooks with chapters and narrators.</summary>
    Audiobook,

    /// <summary>Podcasts ingested from RSS feeds.</summary>
    Podcast,

    /// <summary>Ebooks (EPUB, PDF).</summary>
    Ebook,

    /// <summary>Comics and manga (CBZ, CBR).</summary>
    Comic,

    /// <summary>Photos and the videos taken with them (PHOTO; the Photos plugin is off unless a server turns it on).</summary>
    Photo,
}
