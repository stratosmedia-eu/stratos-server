// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Preferences;

namespace Stratos.Database.Postgres.Preferences;

/// <summary>The Postgres implementation of <see cref="IPreferenceResolver"/>: one query walks profile, account, server.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class PreferenceResolver(IDbConnectionFactory db) : IPreferenceResolver
{
    // A profile's value counts only when the profile belongs to the account: a caller cannot read another account's
    // profile settings by passing its ID.
    private const string Resolve = """
        SELECT p.value AS Value, p.scope AS Scope
        FROM preferences AS p
        WHERE p.key = @Key
          AND (p.scope = 'server'
               OR (p.scope = 'account' AND p.scope_id = @AccountId)
               OR (p.scope = 'profile' AND p.scope_id = @ProfileId
                   AND EXISTS (SELECT 1 FROM profiles AS pr WHERE pr.id = @ProfileId AND pr.account_id = @AccountId)))
        ORDER BY CASE p.scope WHEN 'profile' THEN 0 WHEN 'account' THEN 1 ELSE 2 END
        LIMIT 1
        """;

    /// <inheritdoc/>
    public async Task<ResolvedPreference?> ResolveAsync(Guid accountId, Guid? profileId, string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            Resolve, new { Key = key, AccountId = accountId, ProfileId = profileId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row is null ? null : new ResolvedPreference(key, row.Value, PreferenceScopes.Parse(row.Scope));
    }

    private sealed record Row(string Value, string Scope);
}
