// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using System.Text.Json;
using Dapper;
using Stratos.Core.Items.Queries;
using Stratos.Database.Sqlite.Access;

namespace Stratos.Database.Sqlite.Items;

internal sealed partial class ItemFacetQueries
{
    /// <inheritdoc/>
    public async Task<(IReadOnlyList<StudioCount> Items, int TotalCount)> ListStudiosAsync(
        StudioBrowseQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfNegative(query.StartIndex);
        if (query.Limit is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(query), "The limit must not be negative.");
        }

        var parameters = new DynamicParameters();
        parameters.Add("ProfileId", query.ProfileId);
        var where = new StringBuilder(Visibility.Item);
        if (query.ParentId is { } parent)
        {
            parameters.Add("ParentId", parent);
            where.Append(" AND (i.library_id = @ParentId OR i.id = @ParentId OR i.parent_id = @ParentId"
                + " OR i.parent_id IN (SELECT child.id FROM media_items AS child WHERE child.parent_id = @ParentId))");
        }

        if (query.Kinds.Count > 0)
        {
            parameters.Add("Kinds", JsonSerializer.Serialize(query.Kinds.Select(kind => kind.Value).Distinct(StringComparer.Ordinal)));
            where.Append(" AND i.kind IN (SELECT value FROM json_each(@Kinds))");
        }

        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            parameters.Add("SearchTerm", query.SearchTerm.Trim());
            where.Append(" AND instr(stratos_lower(c.name), stratos_lower(@SearchTerm)) > 0");
        }

        var grouped = $"""
            SELECT MIN(c.name) AS name, COUNT(DISTINCT i.id) AS item_count
            FROM media_item_companies AS c
            JOIN media_items AS i ON i.id = c.media_item_id
            JOIN libraries AS l ON l.id = i.library_id AND l.media_type = 'video'
            WHERE c.kind = 'studio' AND {where}
            GROUP BY stratos_lower(c.name)
            """;
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var total = query.IncludeTotalCount
            ? await connection.ExecuteScalarAsync<long>(new CommandDefinition(
                $"SELECT count(*) FROM ({grouped}) AS studios", parameters, cancellationToken: cancellationToken)).ConfigureAwait(false)
            : 0;
        if (query.Limit == 0 || (query.IncludeTotalCount && query.StartIndex >= total))
        {
            return ([], checked((int)total));
        }

        parameters.Add("Limit", query.Limit ?? -1);
        parameters.Add("StartIndex", query.StartIndex);
        var rows = await connection.QueryAsync<FacetCountRow>(new CommandDefinition(
            $"""
            SELECT name, item_count FROM ({grouped}) AS studios
            ORDER BY name COLLATE stratos_unicode, name
            LIMIT @Limit OFFSET @StartIndex
            """, parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return ([.. rows.Select(row => new StudioCount(row.Name, row.ItemCount))], checked((int)total));
    }
}
