// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Progress;

/// <summary>
/// What the current profile has done with an item: resume point and played state.
/// </summary>
/// <param name="PositionMs">
/// The resume position, in milliseconds from the start. Zero when the item was not started or was finished.
/// </param>
/// <param name="IsPlayed">Whether the profile has finished the item.</param>
/// <param name="InWatchlist">
/// <c>true</c> when the profile has the item on its list (PROG-06); omitted when it does not.
/// </param>
/// <param name="LastPlayedAt">
/// When the profile last played the item. Clients that merge several servers use the most recent one
/// (DECISIONS.md D-14).
/// </param>
public sealed record UserItemDataDto(long PositionMs, bool IsPlayed, DateTimeOffset? LastPlayedAt = null, bool? InWatchlist = null);
