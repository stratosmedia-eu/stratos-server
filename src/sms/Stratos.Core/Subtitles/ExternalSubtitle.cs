// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Subtitles;

/// <summary>A subtitle file that lies next to an item's video, found by the scan (SUB-01).</summary>
/// <param name="ItemId">The item the subtitle belongs to.</param>
/// <param name="Path">The path of the file relative to the item's root, with <c>/</c> between segments.</param>
/// <param name="Codec">The subtitle format as FFmpeg names its codec (see <see cref="SidecarSubtitle.Codec"/>).</param>
/// <param name="Language">The ISO 639-2 language code, or <c>null</c>.</param>
/// <param name="Title">The extra words of the file name, or <c>null</c>.</param>
/// <param name="IsForced">Whether it holds only forced subtitles.</param>
/// <param name="IsHearingImpaired">Whether it is for the deaf and hard of hearing (SDH).</param>
/// <param name="IsDefault">Whether the file name marks it as the default.</param>
/// <param name="SizeBytes">The size of the file.</param>
/// <param name="ModifiedAt">When the file last changed; a cached conversion is valid for this value (SUB-02).</param>
public sealed record ExternalSubtitle(
    Guid ItemId,
    string Path,
    string Codec,
    string? Language,
    string? Title,
    bool IsForced,
    bool IsHearingImpaired,
    bool IsDefault,
    long SizeBytes,
    DateTimeOffset ModifiedAt);
