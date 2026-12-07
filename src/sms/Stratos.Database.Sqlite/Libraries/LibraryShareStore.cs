// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Libraries;
using Stratos.Core.Database;

namespace Stratos.Database.Sqlite.Libraries;

/// <summary>The SQLite implementation of <see cref="ILibraryShareStore"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class LibraryShareStore(IDbConnectionFactory db) : ILibraryShareStore
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<Guid>> GetAccountIdsAsync(Guid libraryId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return [.. await connection.QueryAsync<Guid>(new CommandDefinition(
            "SELECT account_id FROM library_shares WHERE library_id = @LibraryId ORDER BY account_id",
            new { LibraryId = libraryId },
            cancellationToken: cancellationToken)).ConfigureAwait(false)];
    }

    /// <inheritdoc/>
    public async Task ReplaceAsync(Guid libraryId, IReadOnlyCollection<Guid> accountIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(accountIds);

        Guid[] keep = [.. accountIds.Distinct()];
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM library_shares WHERE library_id = @LibraryId AND account_id NOT IN (SELECT value FROM json_each(@Keep))",
            new { LibraryId = libraryId, Keep = keep },
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO library_shares (library_id, account_id) VALUES (@LibraryId, @AccountId) ON CONFLICT (library_id, account_id) DO NOTHING",
            keep.Select(accountId => new { LibraryId = libraryId, AccountId = accountId }),
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }
}
