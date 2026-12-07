// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Migration.Plex;

namespace Stratos.Database.Sqlite.Migration;

/// <summary>The Sqlite implementation of <see cref="IImportTargetQueries"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class ImportTargetQueries(IDbConnectionFactory db) : IImportTargetQueries
{
    private const string Items = """
        SELECT i.id AS Id, i.kind AS Kind, i.parent_id AS ParentId, i.index_number AS IndexNumber, i.index_number_end AS IndexNumberEnd,
               i.external_ids AS ExternalIds
        FROM media_items AS i
        JOIN libraries AS l ON l.id = i.library_id
        WHERE l.media_type = 'video' AND i.kind IN ('movie', 'series', 'season', 'episode')
        """;

    private const string Files = """
        SELECT i.id AS ItemId, r.location AS RootLocation, i.path AS Path, COALESCE(f.size_bytes, 0) AS SizeBytes
        FROM media_items AS i
        JOIN libraries AS l ON l.id = i.library_id
        JOIN library_roots AS r ON r.id = i.root_id
        LEFT JOIN media_item_files AS f ON f.media_item_id = i.id
        WHERE l.media_type = 'video' AND i.kind IN ('movie', 'episode') AND i.path IS NOT NULL
        UNION
        SELECT p.media_item_id, r.location, p.path, p.size_bytes
        FROM media_item_parts AS p
        JOIN media_items AS i ON i.id = p.media_item_id
        JOIN libraries AS l ON l.id = i.library_id
        JOIN library_roots AS r ON r.id = p.root_id
        WHERE l.media_type = 'video' AND i.kind IN ('movie', 'episode')
        """;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ImportTargetItem>> ListVideoItemsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var items = (await connection.QueryAsync<ItemRow>(new CommandDefinition(Items, cancellationToken: cancellationToken)).ConfigureAwait(false)).ToList();
        var files = (await connection.QueryAsync<FileRow>(new CommandDefinition(Files, cancellationToken: cancellationToken)).ConfigureAwait(false))
            .ToLookup(row => row.ItemId, row => new ImportTargetFile(row.RootLocation, row.Path, row.SizeBytes));
        return [.. items.Select(row => new ImportTargetItem(
            row.Id,
            row.Kind,
            row.ParentId,
            (int?)row.IndexNumber,
            (int?)row.IndexNumberEnd,
            JsonSerializer.Deserialize<Dictionary<string, string>>(row.ExternalIds) ?? [],
            [.. files[row.Id]]))];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Guid>> ListProfileIdsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return [.. await connection.QueryAsync<Guid>(new CommandDefinition("SELECT id FROM profiles", cancellationToken: cancellationToken)).ConfigureAwait(false)];
    }

    private sealed record ItemRow(Guid Id, string Kind, Guid? ParentId, long? IndexNumber, long? IndexNumberEnd, string ExternalIds);

    private sealed record FileRow(Guid ItemId, string RootLocation, string Path, long SizeBytes);
}
