// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Subtitles;

/// <summary>One cue of a subtitle track.</summary>
/// <param name="StartMs">When the cue appears, in milliseconds from the start of the video.</param>
/// <param name="EndMs">When the cue disappears, in milliseconds.</param>
/// <param name="Text">The text; line breaks are <c>\n</c>, inline tags such as <c>&lt;i&gt;</c> are kept.</param>
public sealed record SubtitleCueDto(long StartMs, long EndMs, string Text);
