// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Events;

/// <summary>
/// A client reported where a profile is in an item. Whether it was stored is not told: the profile's other devices want
/// every report, to follow along (<c>PlaybackSync</c>).
/// </summary>
/// <param name="ProfileId">The profile that is playing.</param>
/// <param name="ItemId">The item.</param>
/// <param name="PositionMs">The reported position, in milliseconds.</param>
/// <param name="IsPaused">Whether playback is paused.</param>
/// <param name="OccurredAt">When the server received the report, in UTC.</param>
public sealed record ProgressReported(Guid ProfileId, Guid ItemId, long PositionMs, bool IsPaused, DateTimeOffset OccurredAt) : IDomainEvent;
