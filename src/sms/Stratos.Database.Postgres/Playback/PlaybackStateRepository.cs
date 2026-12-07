// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;
using Stratos.Core.Playback;

namespace Stratos.Database.Postgres.Playback;

/// <summary>The PostgreSQL implementation of <see cref="IPlaybackStateRepository"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class PlaybackStateRepository(IDbConnectionFactory db) : IPlaybackStateRepository
{
    /// <inheritdoc/>
    public async Task<PlaybackState?> GetAsync(Guid profileId, Guid mediaItemId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<PlaybackStateRow>(
            new CommandDefinition(
                """
                SELECT profile_id, media_item_id, position_ms, is_played, last_played_at
                FROM playback_states
                WHERE profile_id = @ProfileId AND media_item_id = @MediaItemId
                """,
                new { ProfileId = profileId, MediaItemId = mediaItemId },
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row?.ToEntity();
    }

    /// <inheritdoc/>
    public async Task SaveAsync(PlaybackState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO playback_states (profile_id, media_item_id, position_ms, is_played, last_played_at)
            VALUES (@ProfileId, @MediaItemId, @PositionMs, @IsPlayed, @LastPlayedAt)
            ON CONFLICT (profile_id, media_item_id) DO UPDATE
            SET position_ms = EXCLUDED.position_ms, is_played = EXCLUDED.is_played, last_played_at = EXCLUDED.last_played_at
            """,
            PlaybackStateRow.From(state),
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task UpdateAsync(Guid profileId, Guid mediaItemId, long? positionMs, bool? isPlayed, DateTimeOffset? lastPlayedAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO playback_states (profile_id, media_item_id, position_ms, is_played, last_played_at)
            VALUES (@ProfileId, @MediaItemId, COALESCE(@PositionMs, 0), COALESCE(@IsPlayed, FALSE), @LastPlayedAt)
            ON CONFLICT (profile_id, media_item_id) DO UPDATE
            SET position_ms = COALESCE(@PositionMs, playback_states.position_ms),
                is_played = COALESCE(@IsPlayed, playback_states.is_played),
                last_played_at = COALESCE(@LastPlayedAt, playback_states.last_played_at)
            """,
            new { ProfileId = profileId, MediaItemId = mediaItemId, PositionMs = positionMs, IsPlayed = isPlayed, LastPlayedAt = lastPlayedAt },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<bool> DeleteAsync(Guid profileId, Guid mediaItemId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var deleted = await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM playback_states WHERE profile_id = @ProfileId AND media_item_id = @MediaItemId",
            new { ProfileId = profileId, MediaItemId = mediaItemId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return deleted > 0;
    }

    /// <inheritdoc/>
    public async Task SetHiddenAsync(Guid profileId, Guid mediaItemId, DateTimeOffset? hiddenAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO playback_states (profile_id, media_item_id, position_ms, is_played, last_played_at, hidden_at)
            VALUES (@ProfileId, @MediaItemId, 0, FALSE, NULL, @Value)
            ON CONFLICT (profile_id, media_item_id) DO UPDATE SET hidden_at = EXCLUDED.hidden_at
            """,
            new { ProfileId = profileId, MediaItemId = mediaItemId, Value = hiddenAt },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task CompleteAsync(Guid profileId, Guid mediaItemId, DateTimeOffset completedAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO playback_states (profile_id, media_item_id, position_ms, is_played, last_played_at, play_count)
            VALUES (@ProfileId, @MediaItemId, 0, TRUE, @CompletedAt, 1)
            ON CONFLICT (profile_id, media_item_id) DO UPDATE
            SET position_ms = EXCLUDED.position_ms, is_played = EXCLUDED.is_played, last_played_at = EXCLUDED.last_played_at,
                play_count = playback_states.play_count + CASE WHEN playback_states.is_played THEN 0 ELSE 1 END
            """,
            new { ProfileId = profileId, MediaItemId = mediaItemId, CompletedAt = completedAt.ToUniversalTime() },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }
}
