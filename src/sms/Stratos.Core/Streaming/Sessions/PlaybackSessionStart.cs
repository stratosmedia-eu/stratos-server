// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Streaming.Sessions;

/// <summary>A started remux or transcode session.</summary>
/// <param name="SessionId">The session; the client stops it with <c>DELETE /api/v1/sessions/{id}</c>.</param>
/// <param name="Path">The path of the playlist on this server, without the stream token (the caller adds it).</param>
/// <param name="ContentType">The media type of what the path returns.</param>
public sealed record PlaybackSessionStart(Guid SessionId, string Path, string ContentType);
