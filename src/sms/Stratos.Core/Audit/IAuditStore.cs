// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>
/// Keeps the audit trail (D-33). Append-only: the interface offers no way to change or delete an entry except
/// <see cref="PurgeAsync"/>, which the retention job calls (and later the erasure's pseudonymisation, AUD-06).
/// </summary>
public interface IAuditStore
{
    /// <summary>
    /// Appends an entry to the chain: one serialised append per transaction, the sequence number is the last plus one, and
    /// the chain head is read and written in the same transaction.
    /// </summary>
    /// <param name="draft">What happened.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The stored entry.</returns>
    Task<AuditEntry> AppendAsync(AuditEntryDraft draft, CancellationToken cancellationToken = default);

    /// <summary>Reads entries in sequence order, for the admin list and for verification in batches.</summary>
    /// <param name="afterSeq">Only entries with a higher sequence number come back; 0 starts at the beginning.</param>
    /// <param name="limit">The most entries to return.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The entries, oldest first.</returns>
    Task<IReadOnlyList<AuditEntry>> ReadPageAsync(long afterSeq, int limit, CancellationToken cancellationToken = default);

    /// <summary>Reads the entries of a range of sequence numbers, both ends included.</summary>
    /// <param name="fromSeq">The first sequence number.</param>
    /// <param name="toSeq">The last sequence number.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The entries that exist in the range, oldest first.</returns>
    Task<IReadOnlyList<AuditEntry>> ReadRangeAsync(long fromSeq, long toSeq, CancellationToken cancellationToken = default);

    /// <summary>Reads the anchors purges left, for verification.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The anchors, by <see cref="AuditAnchor.AfterSeq"/>.</returns>
    Task<IReadOnlyList<AuditAnchor>> ReadAnchorsAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads the head of the chain and how many entries are redacted, for a checkpoint (AUD-02).</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The newest entry's number and hash (or the newest anchor's, when a purge removed the newest entries), with the number of
    /// redacted entries up to it; <c>null</c> when nothing was ever written.
    /// </returns>
    Task<AuditHead?> ReadHeadAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes whole entries past their retention, in one transaction, and writes an <see cref="AuditAnchor"/> for each run it
    /// removed. Failed sign-ins past <see cref="AuditPurgeCutoffs.FailedSignInIpBeforeMs"/> keep their entry but lose the full
    /// source address (<see cref="AuditEntryDraft.FullSourceIp"/>), which is outside the hash, so they stay unredacted (R2).
    /// </summary>
    /// <param name="cutoffs">The moments before which entries go.</param>
    /// <param name="nowMs">The time of the purge, epoch milliseconds UTC.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>What was done.</returns>
    Task<AuditPurgeSummary> PurgeAsync(AuditPurgeCutoffs cutoffs, long nowMs, CancellationToken cancellationToken = default);
}
