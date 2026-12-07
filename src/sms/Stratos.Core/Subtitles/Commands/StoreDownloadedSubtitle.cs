// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Subtitles.Commands;

/// <summary>A subtitle a provider delivered, to be kept for an item (BAB-02.2).</summary>
/// <param name="ItemId">The video it belongs to.</param>
/// <param name="Language">Its language, as a code or a word <see cref="LanguageCodes"/> knows (<c>hr</c>, <c>hrv</c>, <c>pt-br</c>).</param>
/// <param name="IsForced">Whether it holds only forced subtitles.</param>
/// <param name="Format">Its format, as a file extension without the dot: <c>srt</c>, <c>ass</c>, <c>ssa</c>, or <c>vtt</c>.</param>
/// <param name="Content">The file's bytes.</param>
public sealed record StoreDownloadedSubtitle(Guid ItemId, string Language, bool IsForced, string Format, ReadOnlyMemory<byte> Content);
