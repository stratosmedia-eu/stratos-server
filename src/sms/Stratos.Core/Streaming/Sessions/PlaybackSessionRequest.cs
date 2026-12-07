// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Streaming.Decisions;

namespace Stratos.Core.Streaming.Sessions;

/// <summary>What a remux or transcode session is started for (STR-02 → STR-03).</summary>
/// <param name="ItemId">The item.</param>
/// <param name="ProfileId">The profile that watches; it may see the item (checked by the caller).</param>
/// <param name="SignInId">The sign-in of the device; its end ends the session's stream token too.</param>
/// <param name="Decision">The plan: which streams, copied or re-encoded, and the limits.</param>
/// <param name="StartPositionMs">Where playback starts, or <c>null</c> for the beginning.</param>
/// <param name="DurationMs">The running time of the item, or <c>null</c> when unknown.</param>
public sealed record PlaybackSessionRequest(Guid ItemId, Guid ProfileId, Guid SignInId, PlaybackDecision Decision, long? StartPositionMs, long? DurationMs);
