// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Collections.Queries;
using Stratos.Core.Database;

namespace Stratos.Database.Postgres.Collections;

/// <summary>The Postgres implementation of <see cref="ICollectionPlayQueries"/> (COLL-03.2). Same order as <c>ICollectionQueries.ListItemIdsAsync</c>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class CollectionPlayQueries(IDbConnectionFactory db) : ICollectionPlayQueries
{
    private const string PlayableSql = $"""
        SELECT ci.item_id AS ItemId, COALESCE(s.is_played, false) AS IsPlayed, COALESCE(s.position_ms, 0) AS PositionMs
        FROM collection_items AS ci
        JOIN collections AS c ON c.id = ci.collection_id
        JOIN media_items AS i ON i.id = ci.item_id
        LEFT JOIN playback_states AS s ON s.media_item_id = i.id AND s.profile_id = @ProfileId
        WHERE ci.collection_id = @Id AND (c.profile_id IS NULL OR c.profile_id = @ProfileId) AND {Access.Visibility.Item}
          AND i.kind IN ('movie', 'episode', 'track', 'audiobook', 'podcastEpisode', 'homeVideo')
        ORDER BY CASE WHEN c.item_order = 'release' THEN i.year IS NULL END,
                 CASE WHEN c.item_order = 'release' THEN i.year END,
                 CASE WHEN c.item_order = 'release' THEN i.sort_title END COLLATE "und-x-icu",
                 ci.position, ci.date_added, ci.item_id
        """;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<CollectionPlayMember>> ListPlayableAsync(Guid collectionId, Guid profileId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<Row>(new CommandDefinition(
            PlayableSql, new { Id = collectionId, ProfileId = profileId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => new CollectionPlayMember(row.ItemId, row.IsPlayed, row.PositionMs))];
    }

    private sealed class Row
    {
        public Guid ItemId { get; init; }

        public bool IsPlayed { get; init; }

        public long PositionMs { get; init; }
    }
}
