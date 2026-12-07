// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Streaming.Sessions;

/// <summary>One WebVTT subtitle track offered in the master playlist of a session (SUB-03.2).</summary>
/// <param name="Name">The name the player shows.</param>
/// <param name="Language">The language tag, or <c>null</c> when the track has none (or one that is not a valid tag).</param>
/// <param name="IsDefault">Whether the player selects it unless the viewer chose otherwise.</param>
/// <param name="IsForced">Whether it holds only the lines that are spoken in a foreign language.</param>
/// <param name="Uri">The URI of the track's media playlist, relative to the master playlist or absolute.</param>
public sealed record HlsSubtitleRendition(string Name, string? Language, bool IsDefault, bool IsForced, string Uri);
