// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Items;

namespace Stratos.Database.Postgres.Items;

/// <summary>The PostgreSQL implementation of <see cref="IVideoBitrateStore"/> (migration 0060).</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class VideoBitrateStore(IDbConnectionFactory db) : IVideoBitrateStore
{
    /// <inheritdoc/>
    public async Task<VideoFileVersion?> GetUnmeasuredVersionAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<VersionRow>(new CommandDefinition(
            """
            SELECT f.size_bytes, f.modified_at
            FROM media_item_files AS f
            WHERE f.media_item_id = @ItemId AND f.missing_since IS NULL
              AND NOT EXISTS (
                  SELECT 1 FROM media_bitrate_measurements AS m
                  WHERE m.media_item_id = f.media_item_id AND m.size_bytes = f.size_bytes AND m.modified_at = f.modified_at)
            """,
            new { ItemId = itemId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row is null ? null : new VideoFileVersion(row.SizeBytes, row.ModifiedAt);
    }

    /// <inheritdoc/>
    public async Task SaveAsync(Guid itemId, int streamIndex, VideoFileVersion version, long? bitrate, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(streamIndex);
        if (bitrate is { } rate)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rate, nameof(bitrate));
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        // The row lock makes this wait for a probe that is replacing the item's streams (it holds a key share lock), so the
        // rate cannot slip between the old streams and the new ones.
        await connection.ExecuteAsync(new CommandDefinition(
            "SELECT 1 FROM media_items WHERE id = @ItemId FOR UPDATE", new { ItemId = itemId }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);

        var parameters = new { ItemId = itemId, StreamIndex = streamIndex, version.SizeBytes, version.ModifiedAt, Bitrate = bitrate };

        // Stored only while the file still is the measured version.
        var stored = await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO media_bitrate_measurements (media_item_id, stream_index, size_bytes, modified_at, bitrate)
            SELECT media_item_id, @StreamIndex, size_bytes, modified_at, @Bitrate
            FROM media_item_files
            WHERE media_item_id = @ItemId AND size_bytes = @SizeBytes AND modified_at = @ModifiedAt
            ON CONFLICT (media_item_id) DO UPDATE SET
                stream_index = excluded.stream_index, size_bytes = excluded.size_bytes, modified_at = excluded.modified_at,
                bitrate = excluded.bitrate
            """,
            parameters,
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (stored > 0 && bitrate is not null)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                """
                UPDATE media_streams SET bitrate = @Bitrate
                WHERE media_item_id = @ItemId AND stream_index = @StreamIndex AND kind = 'video' AND bitrate IS NULL
                """,
                parameters,
                transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private sealed class VersionRow
    {
        public long SizeBytes { get; set; }

        public DateTimeOffset ModifiedAt { get; set; }
    }
}
