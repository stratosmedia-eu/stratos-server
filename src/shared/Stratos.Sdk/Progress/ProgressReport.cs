// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Progress;

/// <summary>
/// The body of <c>POST /api/v1/accounts/me/progress</c> and of the <c>ReportProgress</c> hub method:
/// where the current profile is in an item.
/// </summary>
/// <param name="ItemId">The item being played.</param>
/// <param name="PositionMs">The playback position, in milliseconds from the start.</param>
/// <param name="IsPaused">Whether playback is paused.</param>
/// <remarks>Clients send it every 10 seconds while playing, and on pause, seek, and stop.</remarks>
public sealed record ProgressReport(Guid ItemId, long PositionMs, bool IsPaused = false);
