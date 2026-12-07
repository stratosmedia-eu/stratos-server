// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Dapper;
using Microsoft.Data.Sqlite;
using Stratos.Core.Accounts;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;
using Stratos.Core.Invites;
using Stratos.Core.Results;
using Stratos.Sdk.Paging;
using Stratos.Database.Sqlite.Accounts;

namespace Stratos.Database.Sqlite.Invites;

/// <summary>The SQLite implementation of <see cref="IInviteStore"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class InviteStore(IDbConnectionFactory db) : IInviteStore
{
    private const string Select = $"SELECT {InviteRow.Columns} FROM invites";

    // Marks the invite used only while it still works: the row's write lock decides between two redeems of one code.
    private const string MarkRedeemed = """
        UPDATE invites SET redeemed_at = @Now, redeemed_account_id = @AccountId
        WHERE id = @Id AND redeemed_at IS NULL AND revoked_at IS NULL AND expires_at > @Now
        """;

    private const string CopyLibraries = """
        INSERT INTO account_libraries (account_id, library_id)
        SELECT @AccountId, library_id FROM invite_libraries WHERE invite_id = @Id
        """;

    /// <inheritdoc/>
    public async Task AddAsync(Invite invite, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invite);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            $"INSERT INTO invites ({InviteRow.Columns}) VALUES ({InviteRow.Parameters})", InviteRow.From(invite), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO invite_libraries (invite_id, library_id) VALUES (@InviteId, @LibraryId)",
            invite.LibraryIds.Select(libraryId => new { InviteId = invite.Id, LibraryId = libraryId }),
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Invite?> FindByCodeHashAsync(byte[] codeHash, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(codeHash);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await ReadOneAsync(connection, Select + " WHERE code_hash = @CodeHash", new { CodeHash = codeHash }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Invite?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await ReadOneAsync(connection, Select + " WHERE id = @Id", new { Id = id }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<(IReadOnlyList<Invite> Invites, int Total)> ListAsync(PageRequest page, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (!page.IsValid)
        {
            throw new ArgumentException("The page request is out of range. Validate or normalize it first.", nameof(page));
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var total = await connection.ExecuteScalarAsync<int>(new CommandDefinition("SELECT COUNT(*) FROM invites", cancellationToken: cancellationToken)).ConfigureAwait(false);
        var rows = (await connection.QueryAsync<InviteRow>(new CommandDefinition(
            Select + " ORDER BY created_at DESC, id DESC LIMIT @PageSize OFFSET @Offset", new { page.PageSize, page.Offset }, cancellationToken: cancellationToken)).ConfigureAwait(false)).ToArray();
        var libraries = (await connection.QueryAsync<(Guid InviteId, Guid LibraryId)>(new CommandDefinition(
            "SELECT invite_id, library_id FROM invite_libraries WHERE invite_id IN (SELECT value FROM json_each(@InviteIds))",
            new { InviteIds = rows.Select(row => row.Id).ToArray() },
            cancellationToken: cancellationToken)).ConfigureAwait(false)).ToLookup(pair => pair.InviteId, pair => pair.LibraryId);
        return ([.. rows.Select(row => row.ToEntity(libraries[row.Id]))], total);
    }

    /// <inheritdoc/>
    public async Task<bool> RevokeAsync(Guid id, DateTimeOffset revokedAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE invites SET revoked_at = @RevokedAt WHERE id = @Id AND redeemed_at IS NULL AND revoked_at IS NULL",
            new { Id = id, RevokedAt = revokedAt },
            cancellationToken: cancellationToken)).ConfigureAwait(false) == 1;
    }

    /// <inheritdoc/>
    public async Task<Result> RedeemAsync(Guid inviteId, Account account, DateTimeOffset redeemedAt, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // The account goes first: the invite's row points at it.
            await connection.ExecuteAsync(new CommandDefinition(AccountRepository.InsertAccount, AccountRow.From(account), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(AccountRepository.InsertProfile, AccountRepository.GetProfileRows(account), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            var parameters = new { Id = inviteId, AccountId = account.Id, Now = redeemedAt };
            if (await connection.ExecuteAsync(new CommandDefinition(MarkRedeemed, parameters, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false) != 1)
            {
                return InviteErrors.Invalid;
            }

            if (!account.HasAllLibraries)
            {
                await connection.ExecuteAsync(new CommandDefinition(CopyLibraries, parameters, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }
        catch (SqliteException exception)
        {
            if (await SqliteConflict.GetUniqueRuleAsync(exception, connection, cancellationToken).ConfigureAwait(false) == "accounts_email_key")
            {
                return AccountErrors.EmailTaken;
            }

            throw;
        }
    }

    private static async Task<Invite?> ReadOneAsync(DbConnection connection, string sql, object parameters, CancellationToken cancellationToken)
    {
        var row = await connection.QuerySingleOrDefaultAsync<InviteRow>(new CommandDefinition(sql, parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var libraryIds = await connection.QueryAsync<Guid>(new CommandDefinition(
            "SELECT library_id FROM invite_libraries WHERE invite_id = @Id", new { row.Id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row.ToEntity(libraryIds);
    }
}
