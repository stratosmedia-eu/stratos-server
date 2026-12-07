// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Subtitles;

/// <summary>A subtitle track as data (<c>GET /api/v1/items/{id}/subtitles/{index}.json</c>).</summary>
/// <param name="Cues">The cues in the order of the track.</param>
public sealed record SubtitleCuesDto(IReadOnlyList<SubtitleCueDto> Cues);
