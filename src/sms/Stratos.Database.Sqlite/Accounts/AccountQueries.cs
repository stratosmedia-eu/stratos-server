// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Accounts.Queries;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Paging;

namespace Stratos.Database.Sqlite.Accounts;

/// <summary>The SQLite implementation of <see cref="IAccountQueries"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class AccountQueries(IDbConnectionFactory db) : IAccountQueries
{
    // The password hash is not selected: a read model has no use for it. The row's required member gets an empty text.
    private const string SelectAccount = """
        SELECT id, email, '' AS password_hash, is_server_admin, is_owner, max_concurrent_streams, is_household, all_libraries, allows_remote_sign_in, rating_country, created_at, updated_at
        FROM accounts
        """;

    // The PIN hash is reduced to "has one" in the database, so it never leaves it.
    private const string SelectProfiles = """
        SELECT id, account_id, household_profile_id, name, CASE WHEN pin_hash IS NULL THEN NULL ELSE 'set' END AS pin_hash,
               is_account_admin, is_kid, rating_group_id, language, avatar_id, created_at, updated_at
        FROM profiles
        """;

    /// <inheritdoc/>
    public async Task<PagedResult<AccountDto>> ListAsync(PageRequest page, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (!page.IsValid)
        {
            throw new ArgumentException("The page request is out of range. Validate or normalize it first.", nameof(page));
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var total = await connection.ExecuteScalarAsync<int>(
            new CommandDefinition("SELECT COUNT(*) FROM accounts", cancellationToken: cancellationToken)).ConfigureAwait(false);
        var rows = (await connection.QueryAsync<AccountRow>(new CommandDefinition(
            SelectAccount + " ORDER BY email, id LIMIT @PageSize OFFSET @Offset",
            new { page.PageSize, page.Offset },
            cancellationToken: cancellationToken)).ConfigureAwait(false)).ToArray();
        var profiles = (await connection.QueryAsync<ProfileRow>(new CommandDefinition(
            SelectProfiles + " WHERE account_id IN (SELECT value FROM json_each(@AccountIds)) ORDER BY created_at, id",
            new { AccountIds = rows.Select(row => row.Id).ToArray() },
            cancellationToken: cancellationToken)).ConfigureAwait(false)).ToLookup(profile => profile.AccountId);
        var access = (await connection.QueryAsync<(Guid AccountId, Guid LibraryId)>(new CommandDefinition(
            "SELECT account_id, library_id FROM account_libraries WHERE account_id IN (SELECT value FROM json_each(@AccountIds))",
            new { AccountIds = rows.Select(row => row.Id).ToArray() },
            cancellationToken: cancellationToken)).ConfigureAwait(false)).ToLookup(pair => pair.AccountId, pair => pair.LibraryId);
        return PagedResult.Create<AccountDto>([.. rows.Select(row => row.ToDto(profiles[row.Id], access[row.Id]))], page, total);
    }

    /// <inheritdoc/>
    public async Task<AccountDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<AccountRow>(
            new CommandDefinition(SelectAccount + " WHERE id = @Id", new { Id = id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var profiles = await connection.QueryAsync<ProfileRow>(new CommandDefinition(
            SelectProfiles + " WHERE account_id = @Id ORDER BY created_at, id", new { Id = id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var libraryIds = await connection.QueryAsync<Guid>(new CommandDefinition(
            "SELECT library_id FROM account_libraries WHERE account_id = @Id", new { Id = id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row.ToDto(profiles, libraryIds);
    }
}
