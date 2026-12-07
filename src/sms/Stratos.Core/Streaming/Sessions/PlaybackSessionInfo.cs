// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Streaming.Decisions;

namespace Stratos.Core.Streaming.Sessions;

/// <summary>What the API layers need to know about a running session: whose it is, and its plan.</summary>
/// <param name="Id">The session.</param>
/// <param name="ItemId">The item.</param>
/// <param name="ProfileId">The profile that watches.</param>
/// <param name="SignInId">The sign-in of the device that started it.</param>
/// <param name="Decision">The plan.</param>
public sealed record PlaybackSessionInfo(Guid Id, Guid ItemId, Guid ProfileId, Guid SignInId, PlaybackDecision Decision);
