// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Playback;

namespace Stratos.Core.Database.Rows;

/// <summary>A row of <c>playback_states</c>.</summary>
public sealed class PlaybackStateRow
{
    /// <summary>Gets or sets the identifier of the profile.</summary>
    public Guid ProfileId { get; set; }

    /// <summary>Gets or sets the identifier of the item.</summary>
    public Guid MediaItemId { get; set; }

    /// <summary>Gets or sets the resume position in milliseconds.</summary>
    public long PositionMs { get; set; }

    /// <summary>Gets or sets a value indicating whether the item counts as played.</summary>
    public bool IsPlayed { get; set; }

    /// <summary>Gets or sets when the profile last played the item.</summary>
    public DateTimeOffset? LastPlayedAt { get; set; }

    /// <summary>Describes a state for a write statement.</summary>
    /// <param name="state">The state.</param>
    /// <returns>The row.</returns>
    public static PlaybackStateRow From(PlaybackState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new()
        {
            ProfileId = state.ProfileId,
            MediaItemId = state.MediaItemId,
            PositionMs = state.PositionMs,
            IsPlayed = state.IsPlayed,
            LastPlayedAt = state.LastPlayedAt,
        };
    }

    /// <summary>Rebuilds the state. A row that breaks a rule is corrupt data, so this throws.</summary>
    /// <returns>The state.</returns>
    public PlaybackState ToEntity() => PlaybackState.Create(ProfileId, MediaItemId, PositionMs, IsPlayed, LastPlayedAt).Value;
}
