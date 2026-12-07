// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Model;

/// <summary>A profile's play queue: what plays, which one now, and how far into it (GLOSSARY: play queue).</summary>
/// <param name="ProfileId">The profile.</param>
/// <param name="TrackIds">The tracks in order.</param>
/// <param name="CurrentPosition">The track playing, an index into <paramref name="TrackIds"/>.</param>
/// <param name="PositionMs">How far into it, in milliseconds.</param>
/// <param name="UpdatedAt">When it was saved.</param>
public sealed record PlayQueueState(Guid ProfileId, IReadOnlyList<Guid> TrackIds, int CurrentPosition, long PositionMs, DateTimeOffset UpdatedAt)
{
    /// <summary>The most tracks a queue holds.</summary>
    public const int MaxTracks = 10_000;

    /// <summary>Tells whether the queue is consistent: a known current track (or an empty queue at 0), a position not below 0.</summary>
    /// <returns><c>true</c> when it may be stored.</returns>
    public bool IsValid() =>
        TrackIds.Count <= MaxTracks
        && PositionMs >= 0
        && !TrackIds.Contains(Guid.Empty)
        && (TrackIds.Count == 0 ? CurrentPosition == 0 : CurrentPosition >= 0 && CurrentPosition < TrackIds.Count);
}
