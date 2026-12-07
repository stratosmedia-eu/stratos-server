// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Dapper;
using Stratos.Core.Collections;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;

namespace Stratos.Database.Postgres.Collections;

/// <summary>The PostgreSQL implementation of <see cref="ICollectionRepository"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class CollectionRepository(IDbConnectionFactory db) : ICollectionRepository
{
    private const string Select = $"SELECT {CollectionRow.Columns} FROM collections";

    private const string UpdateRow = """
        UPDATE collections
        SET name = @Name, sort_name = @SortName, overview = @Overview, item_order = @ItemOrder, date_modified = @DateModified
        WHERE id = @Id
        """;

    private const string InsertItem = """
        INSERT INTO collection_items (collection_id, item_id, position, is_automatic, date_added)
        VALUES (@CollectionId, @ItemId, @Position, @IsAutomatic, @DateAdded)
        """;

    private const string InsertExclusion = """
        INSERT INTO collection_exclusions (collection_id, item_id, date_excluded)
        VALUES (@CollectionId, @ItemId, @DateExcluded)
        """;

    /// <inheritdoc/>
    public async Task<Collection?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await ReadOneAsync(connection, Select + " WHERE id = @Id", new { Id = id }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Collection?> FindBySourceAsync(CollectionSource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await ReadOneAsync(
            connection, Select + " WHERE source = @Kind AND source_key = @Key", new { source.Kind, source.Key }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task AddAsync(Collection collection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collection);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            $"INSERT INTO collections ({CollectionRow.Columns}) VALUES ({CollectionRow.Parameters})",
            CollectionRow.From(collection),
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        await WriteMembersAsync(connection, transaction, collection, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<bool> UpdateAsync(Collection collection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collection);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        if (await connection.ExecuteAsync(new CommandDefinition(UpdateRow, CollectionRow.From(collection), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false) != 1)
        {
            return false;
        }

        var parameters = new { collection.Id };
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM collection_items WHERE collection_id = @Id", parameters, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM collection_exclusions WHERE collection_id = @Id", parameters, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await WriteMembersAsync(connection, transaction, collection, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc/>
    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM collections WHERE id = @Id", new { Id = id }, cancellationToken: cancellationToken)).ConfigureAwait(false) == 1;
    }

    private static async Task WriteMembersAsync(DbConnection connection, DbTransaction transaction, Collection collection, CancellationToken cancellationToken)
    {
        await connection.ExecuteAsync(new CommandDefinition(
            InsertItem, CollectionItemRow.From(collection), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            InsertExclusion, CollectionExclusionRow.From(collection), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    private static async Task<Collection?> ReadOneAsync(DbConnection connection, string sql, object parameters, CancellationToken cancellationToken)
    {
        var row = await connection.QuerySingleOrDefaultAsync<CollectionRow>(new CommandDefinition(sql, parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var items = await connection.QueryAsync<CollectionItemRow>(new CommandDefinition(
            """
            SELECT collection_id, item_id, position, is_automatic, date_added
            FROM collection_items WHERE collection_id = @Id ORDER BY position, date_added, item_id
            """,
            new { row.Id },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        var exclusions = await connection.QueryAsync<CollectionExclusionRow>(new CommandDefinition(
            "SELECT collection_id, item_id, date_excluded FROM collection_exclusions WHERE collection_id = @Id ORDER BY date_excluded, item_id",
            new { row.Id },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row.ToEntity(items, exclusions);
    }
}
