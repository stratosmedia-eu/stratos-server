// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Playback;

/// <summary>One segment in an item's playback timeline, in milliseconds.</summary>
/// <param name="Kind">What the segment contains.</param>
/// <param name="StartMs">The start of the segment, inclusive.</param>
/// <param name="EndMs">The end of the segment, exclusive.</param>
public sealed record ItemSegmentDto(ItemSegmentKind Kind, long StartMs, long EndMs);

/// <summary>The kinds of segments in an item's playback timeline.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<ItemSegmentKind>))]
public enum ItemSegmentKind
{
    /// <summary>Opening titles.</summary>
    Intro,

    /// <summary>End credits.</summary>
    Credits,

    /// <summary>A recap of earlier events.</summary>
    Recap,

    /// <summary>A preview of later events.</summary>
    Preview,
}
