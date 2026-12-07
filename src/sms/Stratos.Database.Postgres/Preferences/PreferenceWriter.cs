// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Preferences;

namespace Stratos.Database.Postgres.Preferences;

/// <summary>The Postgres implementation of <see cref="IPreferenceWriter"/>: upserts and deletes on the profile, account and server scope.</summary>
/// <param name="db">Opens the connections.</param>
/// <param name="time">The clock for the update time.</param>
internal sealed class PreferenceWriter(IDbConnectionFactory db, TimeProvider time) : IPreferenceWriter
{
    // The profile must belong to the account, so a caller cannot write another account's profile settings.
    private const string Upsert = """
        INSERT INTO preferences (id, scope, scope_id, key, value, updated_at)
        SELECT @Id, 'profile', @ProfileId, @Key, @Value, @Now
        WHERE EXISTS (SELECT 1 FROM profiles AS pr WHERE pr.id = @ProfileId AND pr.account_id = @AccountId)
        ON CONFLICT (scope, scope_id, key) WHERE scope_id IS NOT NULL
        DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at
        """;

    private const string UpsertAccount = """
        INSERT INTO preferences (id, scope, scope_id, key, value, updated_at)
        SELECT @Id, 'account', @AccountId, @Key, @Value, @Now
        WHERE EXISTS (SELECT 1 FROM accounts AS a WHERE a.id = @AccountId)
        ON CONFLICT (scope, scope_id, key) WHERE scope_id IS NOT NULL
        DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at
        """;

    private const string UpsertServer = """
        INSERT INTO preferences (id, scope, scope_id, key, value, updated_at)
        VALUES (@Id, 'server', NULL, @Key, @Value, @Now)
        ON CONFLICT (key) WHERE scope_id IS NULL
        DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at
        """;

    private const string DeleteProfile = """
        DELETE FROM preferences
        WHERE scope = 'profile' AND scope_id = @ProfileId AND key = @Key
          AND EXISTS (SELECT 1 FROM profiles AS pr WHERE pr.id = @ProfileId AND pr.account_id = @AccountId)
        """;

    private const string DeleteAccount = "DELETE FROM preferences WHERE scope = 'account' AND scope_id = @AccountId AND key = @Key";

    private const string DeleteServer = "DELETE FROM preferences WHERE scope = 'server' AND scope_id IS NULL AND key = @Key";

    /// <inheritdoc/>
    public async Task<bool> SetProfileValueAsync(Guid accountId, Guid profileId, string key, string value, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(value);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var changed = await connection.ExecuteAsync(new CommandDefinition(
            Upsert, new { Id = Guid.CreateVersion7(), AccountId = accountId, ProfileId = profileId, Key = key, Value = value, Now = time.GetUtcNow() }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return changed > 0;
    }

    /// <inheritdoc/>
    public async Task<bool> SetAccountValueAsync(Guid accountId, string key, string value, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(value);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var changed = await connection.ExecuteAsync(new CommandDefinition(
            UpsertAccount, new { Id = Guid.CreateVersion7(), AccountId = accountId, Key = key, Value = value, Now = time.GetUtcNow() }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return changed > 0;
    }

    /// <inheritdoc/>
    public async Task SetServerValueAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(value);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            UpsertServer, new { Id = Guid.CreateVersion7(), Key = key, Value = value, Now = time.GetUtcNow() }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task ClearValueAsync(PreferenceScope scope, Guid accountId, Guid? profileId, string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        var sql = scope switch
        {
            PreferenceScope.Profile => DeleteProfile,
            PreferenceScope.Account => DeleteAccount,
            _ => DeleteServer,
        };
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            sql, new { AccountId = accountId, ProfileId = profileId, Key = key }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }
}
