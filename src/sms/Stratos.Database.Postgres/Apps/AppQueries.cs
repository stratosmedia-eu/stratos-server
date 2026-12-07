// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Apps;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;
using Stratos.Sdk.Apps;

namespace Stratos.Database.Postgres.Apps;

/// <summary>The Postgres implementation of <see cref="IAppQueries"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class AppQueries(IDbConnectionFactory db) : IAppQueries
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<AppDto>> ListForAccountAsync(Guid accountId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<AppRow>(new CommandDefinition(
            """
            SELECT a.app_id, a.name, a.version, a.tier, a.clients,
                   s.id AS store_id, s.name AS store_name, s.is_official AS store_is_official
            FROM installed_apps AS a
            JOIN package_stores AS s ON s.id = a.store_id
            WHERE a.all_accounts
               OR EXISTS (SELECT 1 FROM installed_app_accounts AS x WHERE x.installed_app_id = a.id AND x.account_id = @AccountId)
            ORDER BY s.is_official DESC, lower(a.name), a.app_id
            """,
            new { AccountId = accountId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => row.ToDto())];
    }
}
