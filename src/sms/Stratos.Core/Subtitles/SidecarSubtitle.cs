// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Subtitles;

/// <summary>What the name of a subtitle file next to a video says about it (SUB-01.1).</summary>
/// <param name="Codec">The subtitle format as FFmpeg names its codec: <c>subrip</c>, <c>ass</c>, <c>ssa</c>, <c>webvtt</c>, <c>microdvd</c>, <c>dvd_subtitle</c> (VobSub, <c>.idx</c>), or <c>hdmv_pgs_subtitle</c> (<c>.sup</c>).</param>
/// <param name="Language">The language as an ISO 639-2 code (<c>hrv</c>), or <c>null</c> when the name gives none.</param>
/// <param name="Title">Words in the name that are neither a language nor a flag (<c>commentary</c>), or <c>null</c>.</param>
/// <param name="IsForced">Whether the name says <c>forced</c>.</param>
/// <param name="IsHearingImpaired">Whether the name says <c>sdh</c>, <c>cc</c>, or <c>hearingimpaired</c>.</param>
/// <param name="IsDefault">Whether the name says <c>default</c>.</param>
public sealed record SidecarSubtitle(string Codec, string? Language, string? Title, bool IsForced, bool IsHearingImpaired, bool IsDefault);
