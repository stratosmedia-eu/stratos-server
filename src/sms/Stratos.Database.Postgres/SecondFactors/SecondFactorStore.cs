// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Auth.SecondFactors;
using Stratos.Core.Database;

namespace Stratos.Database.Postgres.SecondFactors;

/// <summary>The Postgres implementation of <see cref="ISecondFactorStore"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class SecondFactorStore(IDbConnectionFactory db) : ISecondFactorStore
{
    private const string Totp = "'totp'";

    /// <inheritdoc/>
    public async Task<bool> AddTotpAsync(TotpFactor factor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(factor);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var added = await connection.ExecuteAsync(new CommandDefinition(
            $"""
            INSERT INTO second_factors (id, account_id, kind, created_at, secret)
            VALUES (@Id, @AccountId, {Totp}, @CreatedAt, @ProtectedSecret)
            ON CONFLICT (account_id) WHERE kind = {Totp} DO NOTHING
            """,
            factor,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return added == 1;
    }

    /// <inheritdoc/>
    public async Task<TotpFactor?> FindTotpAsync(Guid accountId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            $"""
            SELECT id AS Id, account_id AS AccountId, secret AS ProtectedSecret, last_used_step AS LastUsedStep, created_at AS CreatedAt
            FROM second_factors WHERE account_id = @AccountId AND kind = {Totp}
            """,
            new { AccountId = accountId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row is null ? null : new TotpFactor(row.Id, row.AccountId, row.ProtectedSecret, row.LastUsedStep, row.CreatedAt);
    }

    /// <inheritdoc/>
    public async Task<bool> TryUseStepAsync(Guid factorId, long timeStep, DateTimeOffset usedAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var updated = await connection.ExecuteAsync(new CommandDefinition(
            $"""
            UPDATE second_factors SET last_used_step = @Step, last_used_at = @UsedAt
            WHERE id = @Id AND kind = {Totp} AND (last_used_step IS NULL OR last_used_step < @Step)
            """,
            new { Id = factorId, Step = timeStep, UsedAt = usedAt },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return updated == 1;
    }

    /// <inheritdoc/>
    public async Task<bool> RemoveTotpAsync(Guid accountId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            $"DELETE FROM second_factors WHERE account_id = @AccountId AND kind = {Totp}",
            new { AccountId = accountId },
            cancellationToken: cancellationToken)).ConfigureAwait(false) == 1;
    }

    private sealed class Row
    {
        public Guid Id { get; set; }

        public Guid AccountId { get; set; }

        public byte[] ProtectedSecret { get; set; } = [];

        public long? LastUsedStep { get; set; }

        public DateTimeOffset CreatedAt { get; set; }
    }
}
