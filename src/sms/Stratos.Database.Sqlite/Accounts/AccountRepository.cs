// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Dapper;
using Microsoft.Data.Sqlite;
using Stratos.Core.Accounts;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;
using Stratos.Core.Results;

namespace Stratos.Database.Sqlite.Accounts;

/// <summary>The SQLite implementation of <see cref="IAccountRepository"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class AccountRepository(IDbConnectionFactory db) : IAccountRepository
{
    private const string SelectAccount = """
        SELECT id, email, password_hash, is_server_admin, is_owner, max_concurrent_streams, is_household, all_libraries, allows_remote_sign_in, rating_country, created_at, updated_at
        FROM accounts
        """;

    private const string SelectProfiles = """
        SELECT id, account_id, household_profile_id, name, pin_hash, pin_key, is_account_admin, is_kid, rating_group_id, language, avatar_id, created_at, updated_at
        FROM profiles
        WHERE account_id = @AccountId
        ORDER BY created_at, id
        """;

    internal const string InsertAccount = """
        INSERT INTO accounts (id, email, password_hash, is_server_admin, is_owner, max_concurrent_streams, is_household, all_libraries, allows_remote_sign_in, rating_country, created_at, updated_at)
        VALUES (@Id, @Email, @PasswordHash, @IsServerAdmin, @IsOwner, @MaxConcurrentStreams, @IsHousehold, @AllLibraries, @AllowsRemoteSignIn, @RatingCountry, @CreatedAt, @UpdatedAt)
        """;

    private const string UpdateAccount = """
        UPDATE accounts
        SET email = @Email, password_hash = @PasswordHash, is_server_admin = @IsServerAdmin,
            max_concurrent_streams = @MaxConcurrentStreams, is_household = @IsHousehold, all_libraries = @AllLibraries, allows_remote_sign_in = @AllowsRemoteSignIn, rating_country = @RatingCountry,
            created_at = @CreatedAt, updated_at = @UpdatedAt
        WHERE id = @Id
        """;

    internal const string InsertProfile = """
        INSERT INTO profiles (id, account_id, household_profile_id, name, pin_hash, pin_key, is_account_admin, is_kid, rating_group_id, language, avatar_id, created_at, updated_at)
        VALUES (@Id, @AccountId, @HouseholdProfileId, @Name, @PinHash, @PinKey, @IsAccountAdmin, @IsKid, @RatingGroupId, @Language, @AvatarId, @CreatedAt, @UpdatedAt)
        """;

    private const string UpsertProfile = InsertProfile + """

        ON CONFLICT (id) DO UPDATE
        SET household_profile_id = EXCLUDED.household_profile_id, name = EXCLUDED.name, pin_hash = EXCLUDED.pin_hash, pin_key = EXCLUDED.pin_key,
            is_account_admin = EXCLUDED.is_account_admin, is_kid = EXCLUDED.is_kid, rating_group_id = EXCLUDED.rating_group_id, language = EXCLUDED.language, avatar_id = EXCLUDED.avatar_id,
            created_at = EXCLUDED.created_at, updated_at = EXCLUDED.updated_at
        WHERE profiles.account_id = EXCLUDED.account_id
        """;

    /// <inheritdoc/>
    public async Task<Account?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await LoadAsync(connection, SelectAccount + " WHERE id = @Id", new { Id = id }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Account?> GetByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);

        // Stored addresses are lower case (Account.Create), so a plain comparison uses the unique index.
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await LoadAsync(connection, SelectAccount + " WHERE email = @Email", new { Email = email.Trim().ToLowerInvariant() }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Account?> GetByProfileIdAsync(Guid profileId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await LoadAsync(
            connection,
            SelectAccount + " WHERE id = (SELECT account_id FROM profiles WHERE id = @ProfileId)",
            new { ProfileId = profileId },
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<int> CountServerAdminsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteScalarAsync<int>(
            new CommandDefinition("SELECT COUNT(*) FROM accounts WHERE is_server_admin", cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Result> AddAsync(Account account, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await connection.ExecuteAsync(new CommandDefinition(InsertAccount, AccountRow.From(account), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(InsertProfile, GetProfileRows(account), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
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

    /// <inheritdoc/>
    public async Task<Result> UpdateAsync(Account account, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var updated = await connection.ExecuteAsync(new CommandDefinition(UpdateAccount, AccountRow.From(account), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            if (updated == 0)
            {
                return AccountErrors.NotFound(account.Id);
            }

            // Removed profiles go first (their playback states go with them), so a new profile can reuse a name.
            await connection.ExecuteAsync(new CommandDefinition(
                "DELETE FROM profiles WHERE account_id = @AccountId AND id NOT IN (SELECT value FROM json_each(@KeptProfileIds))",
                new { AccountId = account.Id, KeptProfileIds = account.Profiles.Select(profile => profile.Id).ToArray() },
                transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);

            var profileRows = GetProfileRows(account);
            var written = await connection.ExecuteAsync(new CommandDefinition(UpsertProfile, profileRows, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            if (written != profileRows.Length)
            {
                throw new InvalidOperationException("A profile of the account belongs to another account.");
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

    /// <inheritdoc/>
    public async Task<bool> TransferOwnershipAsync(Guid fromAccountId, Guid toAccountId, DateTimeOffset changedAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        // BEGIN IMMEDIATE: the database takes its write lock before anything is read, so no delete of either account
        // or of their profiles (all of them write) gets in between; it waits until the transfer is done.
        await using var transaction = await connection.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken).ConfigureAwait(false);
        var locked = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM accounts WHERE id IN (@FromId, @ToId)", new { FromId = fromAccountId, ToId = toAccountId }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (locked != 2)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return false;
        }

        // The old owner first: the unique index allows one owner at a time.
        var cleared = await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE accounts SET is_owner = 0, updated_at = @ChangedAt WHERE id = @FromId AND is_owner",
            new { FromId = fromAccountId, ChangedAt = changedAt }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var set = cleared == 1 && await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE accounts SET is_owner = 1, updated_at = @ChangedAt WHERE id = @ToId AND is_server_admin",
            new { ToId = toAccountId, ChangedAt = changedAt }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false) == 1;
        if (!set)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return false;
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc/>
    public async Task<bool> SetOwnerIfNoneAsync(Guid accountId, DateTimeOffset changedAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var set = await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE accounts SET is_owner = 1, updated_at = @ChangedAt WHERE id = @Id AND is_server_admin AND NOT EXISTS (SELECT 1 FROM accounts WHERE is_owner)",
            new { Id = accountId, ChangedAt = changedAt }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return set == 1;
    }

    /// <inheritdoc/>
    public async Task<bool> SetFirstPinAsync(Guid accountId, Guid profileId, string pinHash, string pinKey, DateTimeOffset changedAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var set = await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE profiles SET pin_hash = @PinHash, pin_key = @PinKey, updated_at = @ChangedAt WHERE id = @ProfileId AND account_id = @AccountId AND pin_hash IS NULL",
            new { AccountId = accountId, ProfileId = profileId, PinHash = pinHash, PinKey = pinKey, ChangedAt = changedAt }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return set == 1;
    }

    /// <inheritdoc/>
    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var deleted = await connection.ExecuteAsync(
            new CommandDefinition("DELETE FROM accounts WHERE id = @Id AND NOT is_owner", new { Id = id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return deleted > 0;
    }

    internal static ProfileRow[] GetProfileRows(Account account) =>
        [.. account.Profiles.Select(profile => ProfileRow.From(account.Id, profile))];

    private static async Task<Account?> LoadAsync(DbConnection connection, string sql, object parameters, CancellationToken cancellationToken)
    {
        var row = await connection.QuerySingleOrDefaultAsync<AccountRow>(new CommandDefinition(sql, parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var profiles = await connection.QueryAsync<ProfileRow>(
            new CommandDefinition(SelectProfiles, new { AccountId = row.Id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row.ToEntity(profiles);
    }
}
