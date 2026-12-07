// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Accounts;
using Stratos.Core.Database;

namespace Stratos.Database.Sqlite.Accounts;

/// <summary>The SQLite implementation of <see cref="ILibraryAccessStore"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class LibraryAccessStore(IDbConnectionFactory db) : ILibraryAccessStore
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<Guid>> GetLibraryIdsAsync(Guid accountId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return [.. await connection.QueryAsync<Guid>(new CommandDefinition(
            "SELECT library_id FROM account_libraries WHERE account_id = @AccountId",
            new { AccountId = accountId },
            cancellationToken: cancellationToken)).ConfigureAwait(false)];
    }

    /// <inheritdoc/>
    public async Task ReplaceAsync(Guid accountId, IReadOnlyCollection<Guid> libraryIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(libraryIds);

        Guid[] keep = [.. libraryIds.Distinct()];
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM account_libraries WHERE account_id = @AccountId AND library_id NOT IN (SELECT value FROM json_each(@Keep))",
            new { AccountId = accountId, Keep = keep },
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO account_libraries (account_id, library_id) VALUES (@AccountId, @LibraryId) ON CONFLICT (account_id, library_id) DO NOTHING",
            keep.Select(libraryId => new { AccountId = accountId, LibraryId = libraryId }),
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }
}
