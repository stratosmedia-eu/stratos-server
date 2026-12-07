// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;

namespace Stratos.Database.Postgres.SignIns;

/// <summary>The PostgreSQL implementation of <see cref="IStartProfileTokenStore"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class StartProfileTokenStore(IDbConnectionFactory db) : IStartProfileTokenStore
{
    /// <inheritdoc/>
    public async Task<bool> SetAsync(StartProfileToken token, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(token);

        // Only for an active sign-in: the SELECT finds no row for one that ended, and nothing is stored.
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO profile_start_tokens (sign_in_id, profile_id, token_hash, profile_stamp, created_at)
            SELECT id, @ProfileId, @TokenHash, @ProfileStamp, @CreatedAt FROM sign_ins WHERE id = @SignInId AND revoked_at IS NULL
            ON CONFLICT (sign_in_id) DO UPDATE
            SET profile_id = EXCLUDED.profile_id, token_hash = EXCLUDED.token_hash, profile_stamp = EXCLUDED.profile_stamp, created_at = EXCLUDED.created_at
            """,
            StartProfileTokenRow.From(token),
            cancellationToken: cancellationToken)).ConfigureAwait(false) > 0;
    }

    /// <inheritdoc/>
    public async Task<StartProfileToken?> FindAsync(Guid signInId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<StartProfileTokenRow>(new CommandDefinition(
            """
            SELECT t.sign_in_id, t.profile_id, t.token_hash, t.profile_stamp, t.created_at
            FROM profile_start_tokens t
            JOIN sign_ins s ON s.id = t.sign_in_id
            WHERE t.sign_in_id = @SignInId AND s.revoked_at IS NULL
            """,
            new { SignInId = signInId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row?.ToEntity();
    }

    /// <inheritdoc/>
    public async Task DeleteAsync(Guid signInId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM profile_start_tokens WHERE sign_in_id = @SignInId",
            new { SignInId = signInId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task DeleteForProfileAsync(Guid profileId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM profile_start_tokens WHERE profile_id = @ProfileId",
            new { ProfileId = profileId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }
}
