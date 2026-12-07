// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Audit;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;

namespace Stratos.Database.Sqlite.Audit;

/// <summary>The SQLite implementation of <see cref="IAuditStore"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class AuditStore(IDbConnectionFactory db) : IAuditStore
{
    private const string Select = $"SELECT {AuditEntryRow.Columns} FROM audit_entries";

    // The first statement of a transaction that writes: SQLite takes the write lock when it starts, so the head read after it
    // cannot go stale (a deferred transaction that reads first can fail on upgrade). Matches no row.
    private const string TakeWriteLock = "UPDATE audit_anchors SET after_seq = after_seq WHERE after_seq < 0";

    private const string MaintenanceOn = "UPDATE audit_maintenance SET active = 1 WHERE id = 1";

    private const string MaintenanceOff = "UPDATE audit_maintenance SET active = 0 WHERE id = 1";

    private const string HeadEntry = "SELECT seq, entry_hash AS Hash FROM audit_entries ORDER BY seq DESC LIMIT 1";

    private const string HeadAnchor = "SELECT after_seq AS Seq, purged_hash AS Hash FROM audit_anchors ORDER BY after_seq DESC LIMIT 1";

    private const string Insert = $"INSERT INTO audit_entries ({AuditEntryRow.Columns}) VALUES ({AuditEntryRow.Parameters})";

    private const string Doomed = """
        FROM audit_entries
        WHERE (trail = 'basic' AND occurred_at_ms < @BasicBeforeMs)
           OR (trail = 'extended' AND event_type <> @Download AND occurred_at_ms < @ExtendedBeforeMs)
           OR (event_type = @Download AND occurred_at_ms < @DownloadsBeforeMs)
        """;

    private const string ClearFullIps = """
        UPDATE audit_entries SET source_ip_full = NULL
        WHERE source_ip_full IS NOT NULL AND occurred_at_ms < @FailedSignInIpBeforeMs
        """;

    /// <inheritdoc/>
    public async Task<AuditEntry> AppendAsync(AuditEntryDraft draft, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(TakeWriteLock, transaction: transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var entry = await AppendChainAsync(connection, transaction, draft, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return entry;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AuditEntry>> ReadPageAsync(long afterSeq, int limit, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<AuditEntryRow>(new CommandDefinition(
            Select + " WHERE seq > @AfterSeq ORDER BY seq LIMIT @Limit", new { AfterSeq = afterSeq, Limit = limit }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return rows.Select(row => row.ToEntity()).ToArray();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AuditEntry>> ReadRangeAsync(long fromSeq, long toSeq, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<AuditEntryRow>(new CommandDefinition(
            Select + " WHERE seq BETWEEN @FromSeq AND @ToSeq ORDER BY seq", new { FromSeq = fromSeq, ToSeq = toSeq }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return rows.Select(row => row.ToEntity()).ToArray();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AuditAnchor>> ReadAnchorsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<AnchorRow>(new CommandDefinition(
            "SELECT after_seq AS AfterSeq, purged_hash AS PurgedHash, purged_count AS PurgedCount, created_at_ms AS CreatedAtMs FROM audit_anchors ORDER BY after_seq",
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return rows.Select(row => new AuditAnchor(row.AfterSeq, row.PurgedHash, (int)row.PurgedCount, row.CreatedAtMs)).ToArray();
    }

    /// <inheritdoc/>
    public async Task<AuditHead?> ReadHeadAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(TakeWriteLock, transaction: transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var head = await ReadHeadAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        if (head is null)
        {
            return null;
        }

        var redacted = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT COUNT(*) FROM audit_entries WHERE redacted = 1 AND seq <= @Seq", new { head.Seq }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new AuditHead(head.Seq, head.Hash, (int)redacted);
    }

    /// <inheritdoc/>
    public async Task<AuditPurgeSummary> PurgeAsync(AuditPurgeCutoffs cutoffs, long nowMs, CancellationToken cancellationToken = default)
    {
        var parameters = new
        {
            cutoffs.BasicBeforeMs,
            cutoffs.ExtendedBeforeMs,
            cutoffs.DownloadsBeforeMs,
            cutoffs.FailedSignInIpBeforeMs,
            Download = AuditEventTypes.ItemDownloaded,
        };

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(TakeWriteLock, transaction: transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);

        // The table's triggers let this transaction, and only it, delete and change entries (AUD-01b); the flag is off again
        // before the commit, and a rollback undoes it. PseudonymiseAsync (AUD-06) sets the same flag in its transaction.
        await connection.ExecuteAsync(new CommandDefinition(MaintenanceOn, transaction: transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);

        var doomed = (await connection.QueryAsync<DoomedRow>(new CommandDefinition(
            "SELECT seq, entry_hash AS Hash, occurred_at_ms AS OccurredAtMs " + Doomed + " ORDER BY seq", parameters, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false)).ToArray();
        if (doomed.Length > 0)
        {
            foreach (var anchor in AuditPurgeRuns.Anchors(doomed.Select(row => (row.Seq, row.Hash)), nowMs))
            {
                await connection.ExecuteAsync(new CommandDefinition(
                    "INSERT INTO audit_anchors (after_seq, purged_hash, purged_count, created_at_ms) VALUES (@AfterSeq, @PurgedHash, @PurgedCount, @CreatedAtMs)",
                    anchor, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            }

            await connection.ExecuteAsync(new CommandDefinition("DELETE " + Doomed, parameters, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        // R2: the full address is outside the hash, so clearing it leaves the entry unredacted and verifiable.
        var truncated = await connection.ExecuteAsync(new CommandDefinition(ClearFullIps, parameters, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);

        await connection.ExecuteAsync(new CommandDefinition(MaintenanceOff, transaction: transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new AuditPurgeSummary(
            doomed.Length, truncated, doomed.Length == 0 ? null : doomed.Min(row => row.OccurredAtMs), doomed.Length == 0 ? null : doomed.Max(row => row.OccurredAtMs));
    }

    private static async Task<AuditEntry> AppendChainAsync(System.Data.Common.DbConnection connection, System.Data.Common.DbTransaction transaction, AuditEntryDraft draft, CancellationToken cancellationToken)
    {
        var head = await ReadHeadAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
        var seq = (head?.Seq ?? 0) + 1;
        var prevHash = head?.Hash ?? AuditChain.GenesisHash;
        var stored = new AuditEntry(seq, draft, prevHash, AuditChain.ComputeHash(seq, draft, prevHash), false, AuditChain.SchemaVersion);
        await connection.ExecuteAsync(new CommandDefinition(Insert, AuditEntryRow.From(stored), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return stored;
    }

    private static async Task<HeadRow?> ReadHeadAsync(System.Data.Common.DbConnection connection, System.Data.Common.DbTransaction transaction, CancellationToken cancellationToken)
    {
        var entry = await connection.QuerySingleOrDefaultAsync<HeadRow>(new CommandDefinition(HeadEntry, transaction: transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var anchor = await connection.QuerySingleOrDefaultAsync<HeadRow>(new CommandDefinition(HeadAnchor, transaction: transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);

        // After a purge the newest entry may be gone; the anchor then holds the head.
        return entry is not null && (anchor is null || entry.Seq > anchor.Seq) ? entry : anchor;
    }

    private sealed record HeadRow(long Seq, byte[] Hash);

    private sealed record DoomedRow(long Seq, byte[] Hash, long OccurredAtMs);

    private sealed record AnchorRow(long AfterSeq, byte[] PurgedHash, long PurgedCount, long CreatedAtMs);
}
