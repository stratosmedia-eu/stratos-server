// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;
using Stratos.Core.RatingGroups;

namespace Stratos.Database.Postgres.RatingGroups;

/// <summary>The PostgreSQL implementation of <see cref="IRatingGroupStore"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class RatingGroupStore(IDbConnectionFactory db) : IRatingGroupStore
{
    private const string SelectGroups = """
        SELECT id, account_id, name, max_min_age, unrated_policy, created_at, updated_at
        FROM rating_groups
        WHERE account_id = @AccountId
        """;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RatingGroup>> ListAsync(Guid accountId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = (await connection.QueryAsync<RatingGroupRow>(new CommandDefinition(
            SelectGroups + " ORDER BY created_at, id",
            new { AccountId = accountId },
            cancellationToken: cancellationToken)).ConfigureAwait(false)).AsList();
        return rows.Count == 0 ? [] : await LoadAsync(connection, accountId, rows, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<RatingGroup?> GetAsync(Guid accountId, Guid groupId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<RatingGroupRow>(new CommandDefinition(
            SelectGroups + " AND id = @GroupId",
            new { AccountId = accountId, GroupId = groupId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row is null ? null : (await LoadAsync(connection, accountId, [row], cancellationToken).ConfigureAwait(false))[0];
    }

    /// <inheritdoc/>
    public async Task AddAsync(RatingGroup group, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(group);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO rating_groups (id, account_id, name, max_min_age, unrated_policy, created_at, updated_at)
            VALUES (@Id, @AccountId, @Name, @MaxMinAge, @UnratedPolicy, @CreatedAt, @UpdatedAt)
            """,
            RatingGroupRow.From(group),
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        await InsertLibrariesAsync(connection, transaction, group, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<bool> UpdateAsync(RatingGroup group, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(group);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var changed = await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE rating_groups
            SET name = @Name, max_min_age = @MaxMinAge, unrated_policy = @UnratedPolicy, updated_at = @UpdatedAt
            WHERE id = @Id AND account_id = @AccountId
            """,
            RatingGroupRow.From(group),
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (changed == 0)
        {
            return false;
        }

        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM rating_group_libraries WHERE rating_group_id = @Id",
            new { group.Id },
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        await InsertLibrariesAsync(connection, transaction, group, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc/>
    public async Task<bool> DeleteAsync(Guid accountId, Guid groupId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM rating_groups WHERE id = @GroupId AND account_id = @AccountId",
            new { AccountId = accountId, GroupId = groupId },
            cancellationToken: cancellationToken)).ConfigureAwait(false) > 0;
    }

    /// <inheritdoc/>
    public async Task<bool> AssignAsync(Guid accountId, Guid groupId, Guid profileId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE profiles
            SET rating_group_id = @GroupId
            WHERE id = @ProfileId AND account_id = @AccountId
              AND EXISTS (SELECT 1 FROM rating_groups WHERE id = @GroupId AND account_id = @AccountId)
            """,
            new { AccountId = accountId, GroupId = groupId, ProfileId = profileId },
            cancellationToken: cancellationToken)).ConfigureAwait(false) > 0;
    }

    /// <inheritdoc/>
    public async Task<bool> UnassignAsync(Guid accountId, Guid groupId, Guid profileId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE profiles SET rating_group_id = NULL WHERE id = @ProfileId AND account_id = @AccountId AND rating_group_id = @GroupId",
            new { AccountId = accountId, GroupId = groupId, ProfileId = profileId },
            cancellationToken: cancellationToken)).ConfigureAwait(false) > 0;
    }

    private static async Task InsertLibrariesAsync(System.Data.Common.DbConnection connection, System.Data.Common.DbTransaction transaction, RatingGroup group, CancellationToken cancellationToken) =>
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO rating_group_libraries (rating_group_id, library_id) VALUES (@RatingGroupId, @LibraryId)",
            group.BlockedLibraryIds.Select(libraryId => new RatingGroupLibraryRow { RatingGroupId = group.Id, LibraryId = libraryId }),
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);

    private static async Task<IReadOnlyList<RatingGroup>> LoadAsync(System.Data.Common.DbConnection connection, Guid accountId, List<RatingGroupRow> rows, CancellationToken cancellationToken)
    {
        // Both lookups go by account, so a group never picks up a library or profile row of another one.
        var libraries = (await connection.QueryAsync<RatingGroupLibraryRow>(new CommandDefinition(
            """
            SELECT l.rating_group_id, l.library_id
            FROM rating_group_libraries l
            JOIN rating_groups g ON g.id = l.rating_group_id
            WHERE g.account_id = @AccountId
            """,
            new { AccountId = accountId },
            cancellationToken: cancellationToken)).ConfigureAwait(false)).ToLookup(row => row.RatingGroupId, row => row.LibraryId);
        var profiles = (await connection.QueryAsync<RatingGroupProfileRow>(new CommandDefinition(
            "SELECT id, rating_group_id FROM profiles WHERE account_id = @AccountId AND rating_group_id IS NOT NULL",
            new { AccountId = accountId },
            cancellationToken: cancellationToken)).ConfigureAwait(false)).ToLookup(row => row.RatingGroupId, row => row.Id);
        return [.. rows.Select(row => row.ToEntity([.. libraries[row.Id]], [.. profiles[row.Id]]))];
    }
}
