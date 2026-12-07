// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;

namespace Stratos.Database.Sqlite.SignIns;

/// <summary>The SQLite implementation of <see cref="ISignInStore"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class SignInStore(IDbConnectionFactory db) : ISignInStore
{
    private const string SignInColumns = "id, account_id, device_id, profile_id, kind, created_at, expires_at, last_used_at, revoked_at";

    private const string TokenColumns = "id, family_id, account_id, token_hash, created_at, expires_at, rotated_at, revoked_at, replaced_by_id";

    private const string InsertToken = """
        INSERT INTO refresh_tokens (id, family_id, account_id, token_hash, created_at, expires_at, rotated_at, revoked_at, replaced_by_id)
        VALUES (@Id, @FamilyId, @AccountId, @TokenHash, @CreatedAt, @ExpiresAt, @RotatedAt, @RevokedAt, @ReplacedById)
        """;

    private const string TouchSignIn = "UPDATE sign_ins SET last_used_at = @Now WHERE id = @SignInId";

    // The guarded read of a rotated token: it takes the row's write lock first, so two grace re-issues of the same token
    // run one after the other, and a token revoked meanwhile is not re-issued.
    private const string LockRotatedToken = "UPDATE refresh_tokens SET replaced_by_id = replaced_by_id WHERE id = @TokenId AND revoked_at IS NULL RETURNING replaced_by_id";

    /// <inheritdoc/>
    public async Task UpsertDeviceAsync(Device device, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(device);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO devices (account_id, device_id, name, client, client_version, created_at, last_seen_at)
            VALUES (@AccountId, @DeviceId, @Name, @Client, @ClientVersion, @CreatedAt, @LastSeenAt)
            ON CONFLICT (account_id, device_id) DO UPDATE
            SET name = EXCLUDED.name, client = EXCLUDED.client, client_version = EXCLUDED.client_version, last_seen_at = EXCLUDED.last_seen_at
            """,
            DeviceRow.From(device),
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task AddAsync(SignIn signIn, RefreshToken firstToken, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(signIn);
        ArgumentNullException.ThrowIfNull(firstToken);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            $"INSERT INTO sign_ins ({SignInColumns}) VALUES (@Id, @AccountId, @DeviceId, @ProfileId, @Kind, @CreatedAt, @ExpiresAt, @LastUsedAt, @RevokedAt)",
            SignInRow.From(signIn),
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(InsertToken, RefreshTokenRow.From(firstToken), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<(RefreshToken Token, SignIn SignIn)?> FindAsync(byte[] tokenHash, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tokenHash);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var token = await connection.QuerySingleOrDefaultAsync<RefreshTokenRow>(new CommandDefinition(
            $"SELECT {TokenColumns} FROM refresh_tokens WHERE token_hash = @TokenHash",
            new { TokenHash = tokenHash },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (token is null)
        {
            return null;
        }

        var signIn = await connection.QuerySingleAsync<SignInRow>(new CommandDefinition(
            $"SELECT {SignInColumns} FROM sign_ins WHERE id = @Id",
            new { Id = token.FamilyId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return (token.ToEntity(), signIn.ToEntity());
    }

    /// <inheritdoc/>
    public async Task<bool> RotateAsync(Guid tokenId, RefreshToken successor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(successor);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        // The guard is in the statement: of two requests with the same token only one finds it unrotated.
        var rotated = await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE refresh_tokens SET rotated_at = @Now, replaced_by_id = @SuccessorId
            WHERE id = @TokenId AND rotated_at IS NULL AND revoked_at IS NULL
            """,
            new { TokenId = tokenId, SuccessorId = successor.Id, Now = successor.CreatedAt },
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (rotated == 0)
        {
            return false;
        }

        await connection.ExecuteAsync(new CommandDefinition(InsertToken, RefreshTokenRow.From(successor), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(TouchSignIn, new { Now = successor.CreatedAt, successor.SignInId }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc/>
    public async Task<bool> ReissueAsync(Guid tokenId, RefreshToken successor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(successor);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var found = (await connection.QueryAsync<Guid?>(new CommandDefinition(
            LockRotatedToken,
            new { TokenId = tokenId },
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false)).ToArray();
        if (found.Length == 0)
        {
            return false;
        }

        await connection.ExecuteAsync(new CommandDefinition(InsertToken, RefreshTokenRow.From(successor), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE refresh_tokens SET replaced_by_id = @SuccessorId WHERE id = @TokenId",
            new { TokenId = tokenId, SuccessorId = successor.Id },
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(TouchSignIn, new { Now = successor.CreatedAt, successor.SignInId }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc/>
    public async Task<bool> RevokeAsync(Guid signInId, DateTimeOffset revokedAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var ended = await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE sign_ins SET revoked_at = @Now WHERE id = @SignInId AND revoked_at IS NULL",
            new { SignInId = signInId, Now = revokedAt },
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE refresh_tokens SET revoked_at = @Now WHERE family_id = @SignInId AND revoked_at IS NULL",
            new { SignInId = signInId, Now = revokedAt },
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ended > 0;
    }

    /// <inheritdoc/>
    public async Task<SignIn?> GetAsync(Guid signInId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<SignInRow>(new CommandDefinition(
            $"SELECT {SignInColumns} FROM sign_ins WHERE id = @Id",
            new { Id = signInId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row?.ToEntity();
    }

    /// <inheritdoc/>
    public async Task<bool> SetProfileAsync(Guid signInId, Guid profileId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE sign_ins SET profile_id = @ProfileId WHERE id = @SignInId AND revoked_at IS NULL",
            new { SignInId = signInId, ProfileId = profileId },
            cancellationToken: cancellationToken)).ConfigureAwait(false) > 0;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Guid>> RevokeAllAsync(Guid accountId, Guid? exceptSignInId, DateTimeOffset revokedAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var parameters = new { AccountId = accountId, Except = exceptSignInId ?? Guid.Empty, Now = revokedAt };
        var ended = (await connection.QueryAsync<Guid>(new CommandDefinition(
            "UPDATE sign_ins SET revoked_at = @Now WHERE account_id = @AccountId AND id <> @Except AND revoked_at IS NULL RETURNING id",
            parameters,
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false)).ToArray();
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE refresh_tokens SET revoked_at = @Now WHERE account_id = @AccountId AND family_id <> @Except AND revoked_at IS NULL",
            parameters,
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return ended;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Guid>> DetachProfileAsync(Guid profileId, DateTimeOffset revokedAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var parameters = new { ProfileId = profileId, Now = revokedAt, Native = EnumText.ToText(SignInKind.Native), Compat = EnumText.ToText(SignInKind.Compat) };
        await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE refresh_tokens SET revoked_at = @Now
            WHERE revoked_at IS NULL
              AND family_id IN (SELECT id FROM sign_ins WHERE profile_id = @ProfileId AND kind = @Compat AND revoked_at IS NULL)
            """,
            parameters,
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        var ended = await connection.QueryAsync<Guid>(new CommandDefinition(
            "UPDATE sign_ins SET revoked_at = @Now WHERE profile_id = @ProfileId AND kind = @Compat AND revoked_at IS NULL RETURNING id",
            parameters,
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        var detached = await connection.QueryAsync<Guid>(new CommandDefinition(
            "UPDATE sign_ins SET profile_id = NULL WHERE profile_id = @ProfileId AND kind = @Native AND revoked_at IS NULL RETURNING id",
            parameters,
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return [.. ended, .. detached];
    }

    /// <inheritdoc/>
    public async Task ExtendAsync(Guid signInId, DateTimeOffset usedAt, DateTimeOffset expiresAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var parameters = new { SignInId = signInId, UsedAt = usedAt, ExpiresAt = expiresAt };
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE sign_ins SET last_used_at = @UsedAt, expires_at = @ExpiresAt WHERE id = @SignInId AND revoked_at IS NULL",
            parameters,
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE refresh_tokens SET expires_at = @ExpiresAt WHERE family_id = @SignInId AND revoked_at IS NULL",
            parameters,
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }
}
