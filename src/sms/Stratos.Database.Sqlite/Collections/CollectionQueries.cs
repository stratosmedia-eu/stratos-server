// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Collections.Queries;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;
using Stratos.Sdk.Collections;
using Stratos.Sdk.Paging;

namespace Stratos.Database.Sqlite.Collections;

/// <summary>The SQLite implementation of <see cref="ICollectionQueries"/>.</summary>
/// <remarks>Members are counted and listed through <see cref="Access.Visibility.Item"/>, the one visibility filter (D-13).</remarks>
/// <param name="db">Opens the connections.</param>
internal sealed class CollectionQueries(IDbConnectionFactory db) : ICollectionQueries
{
    // The collections a profile sees: its own, and server collections with a title it may see (all of them for a server
    // admin). Another profile's collection is never selected.
    private const string Seen = $"""
        SELECT {CollectionSummaryRow.Columns},
               (SELECT count(*) FROM collection_items AS ci
                JOIN media_items AS i ON i.id = ci.item_id
                WHERE ci.collection_id = c.id AND {Access.Visibility.Item}) AS item_count
        FROM collections AS c
        {CollectionSummaryRow.ImageJoin}
        WHERE (c.profile_id = @ProfileId OR c.profile_id IS NULL)
        """;

    private const string Visible = "(v.profile_id IS NOT NULL OR @IsServerAdmin OR v.item_count > 0)";

    private const string ContainingItemSql = $"""
        WITH requested AS (
            SELECT i.id, i.kind, i.parent_id
            FROM media_items AS i
            WHERE i.id = @ItemId AND {Access.Visibility.Item}
        ), membership_target AS (
            SELECT id FROM requested WHERE kind <> 'episode'
            UNION ALL
            SELECT i.id
            FROM requested AS r
            JOIN media_items AS p ON p.id = r.parent_id
            JOIN media_items AS i ON i.id = CASE WHEN p.kind = 'season' THEN p.parent_id ELSE p.id END
            WHERE r.kind = 'episode' AND i.kind = 'series' AND {Access.Visibility.Item}
        )
        SELECT v.*
        FROM requested
        LEFT JOIN (
            {Seen} AND c.id IN (
                SELECT ci.collection_id FROM collection_items AS ci JOIN membership_target AS m ON m.id = ci.item_id)
        ) AS v ON v.item_count > 0
        ORDER BY v.sort_name COLLATE stratos_unicode, v.name COLLATE stratos_unicode, v.id
        """;

    // Release order: year (unknown last), then title; the position breaks ties and is the whole order by hand.
    private const string ItemIdsSql = $"""
        SELECT ci.item_id
        FROM collection_items AS ci
        JOIN collections AS c ON c.id = ci.collection_id
        JOIN media_items AS i ON i.id = ci.item_id
        WHERE ci.collection_id = @Id AND (c.profile_id IS NULL OR c.profile_id = @ProfileId) AND {Access.Visibility.Item}
        ORDER BY CASE WHEN c.item_order = 'release' THEN i.year IS NULL END,
                 CASE WHEN c.item_order = 'release' THEN i.year END,
                 CASE WHEN c.item_order = 'release' THEN i.sort_title END COLLATE stratos_unicode,
                 ci.position, ci.date_added, ci.item_id
        """;

    /// <inheritdoc/>
    public async Task<PagedResult<CollectionDto>> ListAsync(Guid profileId, bool isServerAdmin, PageRequest page, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (!page.IsValid)
        {
            throw new ArgumentException("The page request is out of range. Validate or normalize it first.", nameof(page));
        }

        var (items, total) = await ListAsync(profileId, isServerAdmin, page.Offset, page.PageSize, includeTotalCount: true, cancellationToken).ConfigureAwait(false);
        return PagedResult.Create(items, page, total);
    }

    /// <inheritdoc/>
    public async Task<(IReadOnlyList<CollectionDto> Items, int TotalCount)> ListAsync(
        Guid profileId, bool isServerAdmin, long offset, int limit, bool includeTotalCount, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        if (limit == 0 && !includeTotalCount)
        {
            return ([], 0);
        }

        var parameters = new { ProfileId = profileId, IsServerAdmin = isServerAdmin, PageSize = limit, Offset = offset };
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var total = includeTotalCount
            ? await connection.ExecuteScalarAsync<long>(new CommandDefinition(
                $"SELECT count(*) FROM ({Seen}) AS v WHERE {Visible}", parameters, cancellationToken: cancellationToken)).ConfigureAwait(false)
            : 0;
        if (limit == 0)
        {
            return ([], checked((int)total));
        }

        var rows = await connection.QueryAsync<CollectionSummaryRow>(new CommandDefinition(
            $"""SELECT v.* FROM ({Seen}) AS v WHERE {Visible} ORDER BY v.sort_name COLLATE stratos_unicode, v.id LIMIT @PageSize OFFSET @Offset""",
            parameters,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return ([.. rows.Select(row => row.ToDto())], checked((int)total));
    }

    /// <inheritdoc/>
    public async Task<CollectionDto?> GetAsync(Guid id, Guid profileId, bool isServerAdmin, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<CollectionSummaryRow>(new CommandDefinition(
            $"SELECT v.* FROM ({Seen} AND c.id = @Id) AS v WHERE {Visible}",
            new { Id = id, ProfileId = profileId, IsServerAdmin = isServerAdmin },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row?.ToDto();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<CollectionDto>?> ListContainingItemAsync(Guid itemId, Guid profileId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = (await connection.QueryAsync<CollectionSummaryRow>(new CommandDefinition(
            ContainingItemSql, new { ItemId = itemId, ProfileId = profileId }, cancellationToken: cancellationToken)).ConfigureAwait(false)).AsList();
        if (rows.Count == 0)
        {
            return null;
        }

        // The left join preserves a visible item that has no collection. Its empty row has no collection id.
        return [.. rows.Where(row => row.Id != Guid.Empty).Select(row => row.ToDto())];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Guid>> ListItemIdsAsync(Guid id, Guid profileId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var ids = await connection.QueryAsync<Guid>(new CommandDefinition(
            ItemIdsSql, new { Id = id, ProfileId = profileId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. ids];
    }
}
