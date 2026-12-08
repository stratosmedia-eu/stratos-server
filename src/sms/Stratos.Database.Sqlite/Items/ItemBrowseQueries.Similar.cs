// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database.Rows;
using Stratos.Core.Items.Queries;
using Stratos.Database.Sqlite.Access;

namespace Stratos.Database.Sqlite.Items;

internal sealed partial class ItemBrowseQueries
{
    // Score each distinct shared genre, credited person, and visible collection once. Rank before projecting
    // browse cards and joining their artwork so related rows cannot multiply a score or truncate the page.
    private const string SimilarSql = $"""
        WITH subject AS (
            SELECT i.id, l.media_type,
                   CASE WHEN i.kind = 'series' THEN i.id
                        WHEN p.kind = 'series' THEN p.id
                        WHEN p.kind = 'season' THEN p.parent_id END AS series_id
            FROM media_items AS i
            JOIN libraries AS l ON l.id = i.library_id
            LEFT JOIN media_items AS p ON p.id = i.parent_id
            WHERE i.id = @Id AND {Visibility.Item}
        ), visible_target AS (
            SELECT id FROM subject
            UNION ALL
            SELECT l.id FROM libraries AS l
            WHERE l.id = @Id AND l.media_type = 'video' AND {Visibility.Library}
                AND NOT EXISTS (SELECT 1 FROM subject)
        ), subject_genres AS (
            SELECT DISTINCT stratos_lower(g.name) AS name
            FROM media_item_genres AS g JOIN subject AS s ON s.id = g.media_item_id
        ), subject_cast AS (
            SELECT c.person_id
            FROM credits AS c JOIN subject AS s ON s.id = c.media_item_id
            WHERE c.kind = 'cast'
            ORDER BY c.position LIMIT 10
        ), subject_directors AS (
            SELECT c.person_id
            FROM credits AS c JOIN subject AS s ON s.id = c.media_item_id
            WHERE c.kind = 'crew' AND c.job = 'Director'
        ), cast_matches AS MATERIALIZED (
            SELECT c.media_item_id, c.person_id, c.position
            FROM credits AS c
            WHERE c.kind = 'cast' AND c.person_id IN (SELECT person_id FROM subject_cast)
        ), matching_titles AS (
            SELECT DISTINCT media_item_id FROM cast_matches
        ), cast_cutoff AS MATERIALIZED (
            -- The last position eligible for scoring, calculated once per title with a matching actor.
            SELECT m.media_item_id, (
                SELECT c.position FROM credits AS c
                WHERE c.media_item_id = m.media_item_id AND c.kind = 'cast'
                ORDER BY c.position LIMIT 1 OFFSET 9
            ) AS position
            FROM matching_titles AS m
        ), shared_people AS (
            SELECT c.media_item_id AS item_id, c.person_id
            FROM cast_cutoff AS cutoff JOIN cast_matches AS c ON c.media_item_id = cutoff.media_item_id
            WHERE cutoff.position IS NULL OR c.position <= cutoff.position
            UNION
            SELECT c.media_item_id, c.person_id
            FROM credits AS c JOIN subject_directors AS dc ON dc.person_id = c.person_id
            WHERE c.kind = 'crew' AND c.job = 'Director'
        ), contributions AS (
            SELECT g.media_item_id AS item_id, count(DISTINCT stratos_lower(g.name)) AS points
            FROM media_item_genres AS g
            WHERE stratos_lower(g.name) IN (SELECT name FROM subject_genres)
            GROUP BY g.media_item_id
            UNION ALL
            SELECT person.item_id, count(*)
            FROM shared_people AS person
            GROUP BY person.item_id
            UNION ALL
            SELECT candidate.item_id, count(*)
            FROM subject AS s
            JOIN collection_items AS original ON original.item_id = s.id
            JOIN collections AS collection ON collection.id = original.collection_id
            JOIN collection_items AS candidate ON candidate.collection_id = original.collection_id
            WHERE collection.profile_id IS NULL OR collection.profile_id = @ProfileId
            GROUP BY candidate.item_id
        ), scores AS (
            SELECT item_id, sum(points) AS score
            FROM contributions
            GROUP BY item_id
        ), ranked AS (
            SELECT i.id, scores.score, t.community_rating, i.year
            FROM scores
            JOIN media_items AS i ON i.id = scores.item_id
            JOIN libraries AS l ON l.id = i.library_id
            JOIN subject AS s ON s.media_type = l.media_type
            LEFT JOIN media_items AS p ON p.id = i.parent_id
            LEFT JOIN media_item_texts AS t ON t.media_item_id = i.id
            WHERE i.id <> s.id AND {Visibility.Item}
                AND (i.kind <> 'episode' OR s.series_id IS NULL
                     OR (CASE WHEN p.kind = 'season' THEN p.parent_id
                              WHEN p.kind = 'series' THEN p.id END) IS DISTINCT FROM s.series_id)
            ORDER BY scores.score DESC, t.community_rating DESC NULLS LAST, i.year DESC NULLS LAST, i.id
            LIMIT @Limit
        ), projected AS (
            {SelectItem}
            JOIN ranked AS r ON r.id = i.id
        )
        SELECT p.*, img.media_item_id AS item_id, img.type, img.ordinal, img.source, img.root_id, img.location,
               img.tag, img.blur_hash, img.width, img.height, img.modified_at
        FROM visible_target
        LEFT JOIN ranked AS r ON TRUE
        LEFT JOIN projected AS p ON p.id = r.id
        LEFT JOIN media_item_images AS img ON img.media_item_id = p.id OR img.media_item_id =
            CASE WHEN p.parent_kind = 'series' THEN p.parent_id
                 WHEN p.parent_kind = 'season' THEN p.grandparent_id END
        ORDER BY r.score DESC, r.community_rating DESC NULLS LAST, r.year DESC NULLS LAST, r.id, img.type, img.ordinal
        """;

    /// <inheritdoc/>
    public async Task<SimilarItems?> ListSimilarAsync(Guid id, Guid profileId, int limit, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, IItemBrowseQueries.MaxSimilarLimit);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<BrowseItemRow, ItemImageRow?, (BrowseItemRow Item, ItemImageRow? Image)>(
            new CommandDefinition(SimilarSql, new { Id = id, ProfileId = profileId, Limit = limit }, cancellationToken: cancellationToken),
            static (item, image) => (item, image),
            splitOn: "item_id").ConfigureAwait(false);
        return SimilarItemRows.ToPage(rows);
    }
}
