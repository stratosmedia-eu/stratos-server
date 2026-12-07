// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Plugin.Music.Model;

namespace Stratos.Plugin.Music.Data;

/// <summary>Playlists and play queues on either database; the statements come from <see cref="MusicSql"/>.</summary>
/// <param name="db">Opens connections.</param>
/// <param name="sql">The statements in the active provider's dialect.</param>
internal sealed class PlaylistStore(IDbConnectionFactory db, MusicSql sql) : IPlaylistStore
{
    /// <inheritdoc/>
    public async Task<Playlist?> GetPlaylistAsync(Guid playlistId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<PlaylistRow>(new CommandDefinition(sql.SelectPlaylist, new { Id = playlistId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var tracks = await connection.QueryAsync<Guid>(new CommandDefinition(sql.SelectPlaylistTracks, new { Id = playlistId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return Playlist.Create(row.Id, row.ProfileId, row.Name, tracks, row.DateCreated, row.DateModified)
            ?? throw new InvalidOperationException($"The stored playlist {row.Id} breaks the playlist rules.");
    }

    /// <inheritdoc/>
    public async Task SavePlaylistAsync(Playlist playlist, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(playlist);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(sql.UpsertPlaylist, new
        {
            playlist.Id,
            playlist.ProfileId,
            playlist.Name,
            playlist.DateCreated,
            playlist.DateModified,
        }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(sql.DeletePlaylistTracks, new { playlist.Id }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (playlist.TrackIds.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                sql.InsertPlaylistTrack,
                playlist.TrackIds.Select((trackId, position) => new { OwnerId = playlist.Id, Position = position, TrackId = trackId }).ToArray(),
                transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<bool> DeletePlaylistAsync(Guid playlistId, Guid profileId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            sql.DeletePlaylist, new { Id = playlistId, ProfileId = profileId }, cancellationToken: cancellationToken)).ConfigureAwait(false) > 0;
    }

    /// <inheritdoc/>
    public async Task<PlayQueueState?> GetPlayQueueAsync(Guid profileId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var key = new { ProfileId = profileId };
        var row = await connection.QuerySingleOrDefaultAsync<QueueRow>(new CommandDefinition(sql.SelectPlayQueue, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var tracks = await connection.QueryAsync<Guid>(new CommandDefinition(sql.SelectPlayQueueTracks, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return new PlayQueueState(row.ProfileId, [.. tracks], row.CurrentPosition, row.PositionMs, row.UpdatedAt);
    }

    /// <inheritdoc/>
    public async Task SavePlayQueueAsync(PlayQueueState queue, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(queue);
        if (!queue.IsValid())
        {
            throw new ArgumentException("The play queue is not consistent; check it with IsValid first.", nameof(queue));
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(sql.UpsertPlayQueue, new
        {
            queue.ProfileId,
            queue.CurrentPosition,
            queue.PositionMs,
            queue.UpdatedAt,
        }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(sql.DeletePlayQueueTracks, new { queue.ProfileId }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (queue.TrackIds.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                sql.InsertPlayQueueTrack,
                queue.TrackIds.Select((trackId, position) => new { OwnerId = queue.ProfileId, Position = position, TrackId = trackId }).ToArray(),
                transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private sealed class PlaylistRow
    {
        public Guid Id { get; init; }

        public Guid ProfileId { get; init; }

        public string Name { get; init; } = string.Empty;

        public DateTimeOffset DateCreated { get; init; }

        public DateTimeOffset DateModified { get; init; }
    }

    private sealed class QueueRow
    {
        public Guid ProfileId { get; init; }

        public int CurrentPosition { get; init; }

        public long PositionMs { get; init; }

        public DateTimeOffset UpdatedAt { get; init; }
    }
}
