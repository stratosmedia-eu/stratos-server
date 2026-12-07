// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Plugin.Music.Metadata.Lrclib;

/// <summary>LRCLIB's answer to <c>/api/get</c>; only the fields Stratos reads.</summary>
/// <param name="Id">LRCLIB's record ID.</param>
/// <param name="Instrumental">Whether the track has no words.</param>
/// <param name="PlainLyrics">The words without times.</param>
/// <param name="SyncedLyrics">The words as LRC.</param>
internal sealed record LrclibLyrics(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("instrumental")] bool Instrumental,
    [property: JsonPropertyName("plainLyrics")] string? PlainLyrics,
    [property: JsonPropertyName("syncedLyrics")] string? SyncedLyrics);
