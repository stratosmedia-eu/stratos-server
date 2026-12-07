// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Playback;

/// <summary>
/// A profile's progress on one item: the position and whether it counts as played (the glossary's
/// "progress"). An aggregate of its own, identified by profile and item.
/// </summary>
/// <remarks>
/// Immutable: each change returns a new instance. When a position is far enough to count as played
/// is decided by the command that reports progress, which knows the item's duration.
/// </remarks>
public sealed class PlaybackState
{
    private PlaybackState(Guid profileId, Guid mediaItemId, long positionMs, bool isPlayed, DateTimeOffset? lastPlayedAt)
    {
        ProfileId = profileId;
        MediaItemId = mediaItemId;
        PositionMs = positionMs;
        IsPlayed = isPlayed;
        LastPlayedAt = lastPlayedAt;
    }

    /// <summary>Gets the identifier of the profile.</summary>
    public Guid ProfileId { get; }

    /// <summary>Gets the identifier of the item.</summary>
    public Guid MediaItemId { get; }

    /// <summary>Gets where playback resumes, in milliseconds from the start. <c>0</c> means "from the beginning".</summary>
    public long PositionMs { get; }

    /// <summary>Gets a value indicating whether the profile has finished the item.</summary>
    public bool IsPlayed { get; }

    /// <summary>
    /// Gets when the profile last played the item or marked it as played, in UTC. <c>null</c> when
    /// neither has happened.
    /// </summary>
    public DateTimeOffset? LastPlayedAt { get; }

    /// <summary>Creates a playback state, new or from stored data.</summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="mediaItemId">The identifier of the item.</param>
    /// <param name="positionMs">Where playback resumes, in milliseconds.</param>
    /// <param name="isPlayed">Whether the profile has finished the item.</param>
    /// <param name="lastPlayedAt">When the profile last played the item or marked it as played.</param>
    /// <returns>The state, or <see cref="PlaybackStateErrors.PositionInvalid"/>.</returns>
    /// <exception cref="ArgumentException">Thrown when an identifier is the empty GUID.</exception>
    public static Result<PlaybackState> Create(
        Guid profileId,
        Guid mediaItemId,
        long positionMs = 0,
        bool isPlayed = false,
        DateTimeOffset? lastPlayedAt = null)
    {
        DomainRules.RequireId(profileId, nameof(profileId));
        DomainRules.RequireId(mediaItemId, nameof(mediaItemId));
        return positionMs < 0
            ? PlaybackStateErrors.PositionInvalid
            : new PlaybackState(profileId, mediaItemId, positionMs, isPlayed, lastPlayedAt?.ToUniversalTime());
    }

    /// <summary>Records that the profile is playing the item at a position.</summary>
    /// <param name="positionMs">The position, in milliseconds.</param>
    /// <param name="now">The current time.</param>
    /// <returns>
    /// The state with the new position and <see cref="LastPlayedAt"/> set to <paramref name="now"/>
    /// (<see cref="IsPlayed"/> is unchanged), or <see cref="PlaybackStateErrors.PositionInvalid"/>.
    /// </returns>
    public Result<PlaybackState> ReportProgress(long positionMs, DateTimeOffset now) =>
        Create(ProfileId, MediaItemId, positionMs, IsPlayed, now);

    /// <summary>Marks the item as played, because the profile finished it or said so.</summary>
    /// <param name="now">The current time.</param>
    /// <returns>The state as played, at position 0, with <see cref="LastPlayedAt"/> set to <paramref name="now"/>.</returns>
    public PlaybackState MarkPlayed(DateTimeOffset now) =>
        new(ProfileId, MediaItemId, 0, isPlayed: true, now.ToUniversalTime());

    /// <summary>Marks the item as not played and forgets the position and when it was last played.</summary>
    /// <returns>The state as not played, at position 0, with no <see cref="LastPlayedAt"/>.</returns>
    /// <remarks>
    /// The item then counts as never played, so it cannot become a series' "last played" episode (the season page's
    /// next up) or lead "recently played" just because it was marked and unmarked.
    /// </remarks>
    public PlaybackState MarkUnplayed() =>
        new(ProfileId, MediaItemId, 0, isPlayed: false, lastPlayedAt: null);
}
