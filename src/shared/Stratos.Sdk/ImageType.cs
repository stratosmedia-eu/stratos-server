// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk;

/// <summary>
/// The role an image plays for a media item. Used in <c>/api/v1/items/{id}/images/{type}</c>.
/// </summary>
/// <remarks>
/// Serialized to JSON as a camelCase string (<c>"primary"</c>, <c>"backdrop"</c>), never as a number.
/// </remarks>
[JsonConverter(typeof(CamelCaseEnumConverter<ImageType>))]
public enum ImageType
{
    /// <summary>The main artwork: poster, album cover, or book cover.</summary>
    Primary,

    /// <summary>A wide background image shown behind the item's details.</summary>
    Backdrop,

    /// <summary>The title logo with a transparent background.</summary>
    Logo,

    /// <summary>A landscape thumbnail, for example an episode still.</summary>
    Thumb,
}
