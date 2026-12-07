// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Audit;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;

namespace Stratos.Database.Postgres.Audit;

/// <summary>The PostgreSQL implementation of <see cref="IAuditCheckpointStore"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class AuditCheckpointStore(IDbConnectionFactory db) : IAuditCheckpointStore
{
    private const string Select = $"SELECT {AuditCheckpointRow.Select} FROM audit_checkpoints";

    /// <inheritdoc/>
    public async Task<bool> AddAsync(AuditCheckpoint checkpoint, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var added = await connection.ExecuteAsync(new CommandDefinition(
            $"INSERT INTO audit_checkpoints ({AuditCheckpointRow.Columns}) VALUES ({AuditCheckpointRow.Parameters}) ON CONFLICT (seq) DO NOTHING",
            AuditCheckpointRow.From(checkpoint), cancellationToken: cancellationToken)).ConfigureAwait(false);
        return added == 1;
    }

    /// <inheritdoc/>
    public async Task<AuditCheckpoint?> ReadLatestAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<AuditCheckpointRow>(new CommandDefinition(
            Select + " ORDER BY seq DESC LIMIT 1", cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row?.ToEntity();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AuditCheckpoint>> ReadAllAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<AuditCheckpointRow>(new CommandDefinition(Select + " ORDER BY seq", cancellationToken: cancellationToken)).ConfigureAwait(false);
        return rows.Select(row => row.ToEntity()).ToArray();
    }
}
