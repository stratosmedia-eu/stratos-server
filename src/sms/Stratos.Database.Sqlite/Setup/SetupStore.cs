// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Dapper;
using Microsoft.Data.Sqlite;
using Stratos.Core.Accounts;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;
using Stratos.Core.Results;
using Stratos.Core.Server;
using Stratos.Core.Setup;
using Stratos.Database.Sqlite.Accounts;

namespace Stratos.Database.Sqlite.Setup;

/// <summary>The SQLite implementation of <see cref="ISetupStore"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class SetupStore(IDbConnectionFactory db) : ISetupStore
{
    private const string HasAccounts = "SELECT EXISTS (SELECT 1 FROM accounts)";

    private const string InsertMarker = """
        INSERT INTO server_settings (key, value, updated_at)
        VALUES (@Key, @JsonValue, @UpdatedAt)
        """;

    private const string UpsertSetting = InsertMarker + """

        ON CONFLICT (key) DO UPDATE SET value = EXCLUDED.value, updated_at = EXCLUDED.updated_at
        """;

    /// <inheritdoc/>
    public async Task<bool> IsCompletedAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(HasAccounts, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Result> CompleteAsync(Account admin, IReadOnlyList<ServerSetting> settings, DateTimeOffset completedAt, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(admin);
        ArgumentNullException.ThrowIfNull(settings);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // The first statement writes, so the transaction holds the write lock from here on; the marker's
            // primary key then decides a race: a second caller fails on it.
            var marker = new { Key = ISetupStore.CompletedAtKey, JsonValue = JsonSerializer.Serialize(completedAt.UtcDateTime), UpdatedAt = completedAt };
            await connection.ExecuteAsync(new CommandDefinition(InsertMarker, marker, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            if (await connection.ExecuteScalarAsync<bool>(new CommandDefinition(HasAccounts, transaction: transaction, cancellationToken: cancellationToken)).ConfigureAwait(false))
            {
                return SetupErrors.AlreadyCompleted;
            }

            var rows = settings.Select(setting => new { setting.Key, setting.JsonValue, UpdatedAt = completedAt }).ToArray();
            await connection.ExecuteAsync(new CommandDefinition(UpsertSetting, rows, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(AccountRepository.InsertAccount, AccountRow.From(admin), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(AccountRepository.InsertProfile, AccountRepository.GetProfileRows(admin), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }
        catch (SqliteException exception)
        {
            if (await SqliteConflict.GetUniqueRuleAsync(exception, connection, cancellationToken).ConfigureAwait(false) == "server_settings_pkey")
            {
                return SetupErrors.AlreadyCompleted;
            }

            throw;
        }
    }
}
