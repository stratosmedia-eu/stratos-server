// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Items.Queries;
using Stratos.Sdk;
using Stratos.Database.Sqlite.Access;

namespace Stratos.Database.Sqlite.Items;

/// <summary>The Sqlite implementation of <see cref="IItemFacetQueries"/>.</summary>
/// <remarks>Every statement carries the visibility predicate (DECISIONS.md D-13); values go through parameters.</remarks>
/// <param name="db">Opens the connections.</param>
internal sealed partial class ItemFacetQueries(IDbConnectionFactory db) : IItemFacetQueries
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<GenreCount>> ListGenresAsync(Guid profileId, Guid? libraryId, IReadOnlyCollection<ItemKind> kinds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        var parameters = new DynamicParameters();
        parameters.Add("ProfileId", profileId);
        var where = new System.Text.StringBuilder(Visibility.Item);
        if (libraryId is { } library)
        {
            parameters.Add("LibraryId", library);
            where.Append(" AND i.library_id = @LibraryId");
        }

        if (kinds.Count > 0)
        {
            parameters.Add("Kinds", JsonSerializer.Serialize(kinds.Select(kind => kind.Value).Distinct(StringComparer.Ordinal)));
            where.Append(" AND i.kind IN (SELECT value FROM json_each(@Kinds))");
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<FacetCountRow>(new CommandDefinition(
            $"""
            SELECT g.name AS Name, COUNT(DISTINCT i.id) AS ItemCount
            FROM media_item_genres AS g
            JOIN media_items AS i ON i.id = g.media_item_id
            JOIN libraries AS l ON l.id = i.library_id AND l.media_type = 'video'
            WHERE {where}
            GROUP BY g.name
            ORDER BY g.name COLLATE stratos_unicode
            """,
            parameters,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => new GenreCount(row.Name, row.ItemCount))];
    }

    /// <inheritdoc/>
    public async Task<ItemFilterFacets> ListFiltersAsync(Guid profileId, Guid? parentId, IReadOnlyCollection<ItemKind> kinds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        var parameters = new DynamicParameters();
        parameters.Add("ProfileId", profileId);
        var where = new System.Text.StringBuilder(Visibility.Item);
        if (parentId is { } parent)
        {
            // A library, or an item whose children and grandchildren count (the same reach as a recursive list).
            parameters.Add("ParentId", parent);
            where.Append(" AND (i.library_id = @ParentId OR i.parent_id = @ParentId OR i.parent_id IN (SELECT c.id FROM media_items AS c WHERE c.parent_id = @ParentId))");
        }

        if (kinds.Count > 0)
        {
            parameters.Add("Kinds", JsonSerializer.Serialize(kinds.Select(kind => kind.Value).Distinct(StringComparer.Ordinal)));
            where.Append(" AND i.kind IN (SELECT value FROM json_each(@Kinds))");
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var genres = await connection.QueryAsync<FacetCountRow>(new CommandDefinition(
            $"""
            SELECT g.name AS Name, COUNT(DISTINCT i.id) AS ItemCount
            FROM media_item_genres AS g
            JOIN media_items AS i ON i.id = g.media_item_id
            JOIN libraries AS l ON l.id = i.library_id AND l.media_type = 'video'
            WHERE {where}
            GROUP BY g.name
            ORDER BY g.name COLLATE stratos_unicode
            """,
            parameters,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        var years = await connection.QueryAsync<int>(new CommandDefinition(
            $"""
            SELECT DISTINCT i.year
            FROM media_items AS i
            JOIN libraries AS l ON l.id = i.library_id AND l.media_type = 'video'
            WHERE i.year IS NOT NULL AND {where}
            ORDER BY i.year DESC
            """,
            parameters,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        var ratings = await connection.QueryAsync<string>(new CommandDefinition(
            $"""
            SELECT DISTINCT r.certification
            FROM media_item_ratings AS r
            JOIN media_items AS i ON i.id = r.media_item_id
            JOIN libraries AS l ON l.id = i.library_id AND l.media_type = 'video'
            WHERE {where}
            ORDER BY r.certification COLLATE stratos_unicode
            """,
            parameters,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return new ItemFilterFacets([.. genres.Select(row => new GenreCount(row.Name, row.ItemCount))], [.. years], [.. ratings]);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<Guid, ItemFacets>> GetFacetsAsync(Guid profileId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        if (itemIds.Count == 0)
        {
            return new Dictionary<Guid, ItemFacets>();
        }

        var ids = itemIds.Distinct().ToArray();
        var parameters = new { ProfileId = profileId, Ids = JsonSerializer.Serialize(ids.Select(id => id.ToString("D", CultureInfo.InvariantCulture))) };
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var genres = (await connection.QueryAsync<GenreOfItem>(new CommandDefinition(
            "SELECT media_item_id AS ItemId, name AS Name FROM media_item_genres WHERE media_item_id IN (SELECT value FROM json_each(@Ids)) ORDER BY media_item_id, position",
            parameters,
            cancellationToken: cancellationToken)).ConfigureAwait(false)).GroupBy(row => row.ItemId).ToDictionary(group => group.Key, group => group.Select(row => row.Name).ToArray());

        // The first studio (films), else the first network (series).
        var studios = (await connection.QueryAsync<NameOfItem>(new CommandDefinition(
            """
            SELECT c.media_item_id AS ItemId, c.name AS Name
            FROM media_item_companies AS c
            WHERE c.media_item_id IN (SELECT value FROM json_each(@Ids))
            ORDER BY c.media_item_id, CASE c.kind WHEN 'studio' THEN 0 ELSE 1 END, c.position
            """,
            parameters,
            cancellationToken: cancellationToken)).ConfigureAwait(false)).GroupBy(row => row.ItemId).ToDictionary(group => group.Key, group => group.First().Name);

        // The certification of the profile's own country first, as in ItemBrowseQueries.GetAsync (D-13).
        var ratings = (await connection.QueryAsync<NameOfItem>(new CommandDefinition(
            """
            SELECT r.media_item_id AS ItemId, r.certification AS Name
            FROM media_item_ratings AS r
            WHERE r.media_item_id IN (SELECT value FROM json_each(@Ids))
            ORDER BY r.media_item_id,
                     CASE
                         WHEN r.country = (SELECT a.rating_country FROM profiles AS p JOIN accounts AS a ON a.id = p.account_id WHERE p.id = @ProfileId) THEN 0
                         WHEN (SELECT a.rating_country FROM profiles AS p JOIN accounts AS a ON a.id = p.account_id WHERE p.id = @ProfileId) IN ('HR', 'AT', 'SI') AND r.country = 'DE' THEN 1
                         WHEN r.country = (SELECT json_extract(value, '$') FROM server_settings WHERE key = 'ratings.country') THEN 2
                         WHEN r.country = 'US' THEN 3
                         ELSE 4
                     END,
                     r.country
            """,
            parameters,
            cancellationToken: cancellationToken)).ConfigureAwait(false)).GroupBy(row => row.ItemId).ToDictionary(group => group.Key, group => group.First().Name);

        return genres.Keys.Concat(studios.Keys).Concat(ratings.Keys).Distinct().ToDictionary(
            id => id,
            id => new ItemFacets(genres.GetValueOrDefault(id) ?? [], studios.GetValueOrDefault(id), ratings.GetValueOrDefault(id)));
    }

    private sealed class FacetCountRow
    {
        public string Name { get; set; } = string.Empty;

        public int ItemCount { get; set; }
    }

    private sealed class GenreOfItem
    {
        public Guid ItemId { get; set; }

        public string Name { get; set; } = string.Empty;
    }

    private sealed class NameOfItem
    {
        public Guid ItemId { get; set; }

        public string Name { get; set; } = string.Empty;
    }
}
