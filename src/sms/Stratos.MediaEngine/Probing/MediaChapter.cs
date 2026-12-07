// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Probing;

/// <summary>A chapter of a media file, as ffprobe lists it.</summary>
/// <param name="Index">The position of the chapter in the file, from 0.</param>
/// <param name="StartMs">Where the chapter starts, in milliseconds.</param>
/// <param name="EndMs">Where the chapter ends, in milliseconds.</param>
/// <param name="Title">The title the file gives the chapter, or <c>null</c>.</param>
public sealed record MediaChapter(int Index, long StartMs, long EndMs, string? Title);
