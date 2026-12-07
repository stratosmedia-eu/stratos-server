// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Streaming.Sessions;

/// <summary>One file of a session: the initialization segment or a media segment.</summary>
/// <param name="State">Whether it can be sent.</param>
/// <param name="Path">Its path on this server when <see cref="PlaybackSessionFileState.Ready"/>, else <c>null</c>.</param>
public sealed record PlaybackSessionFile(PlaybackSessionFileState State, string? Path);
