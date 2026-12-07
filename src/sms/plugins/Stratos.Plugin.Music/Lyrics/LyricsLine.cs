// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Lyrics;

/// <summary>One line of synced lyrics: when it starts, and its words (empty for a pause).</summary>
/// <param name="TimeMs">The start, in milliseconds from the start of the track.</param>
/// <param name="Text">The words.</param>
public sealed record LyricsLine(long TimeMs, string Text);
