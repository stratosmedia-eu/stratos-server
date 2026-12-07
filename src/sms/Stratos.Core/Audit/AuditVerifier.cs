// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using Stratos.Core.Results;

namespace Stratos.Core.Audit;

/// <summary>
/// Verifies the audit trail (D-33, AUD-02): walks the chain in batches, checks every link and every hash, accepts a redacted
/// entry only with its recorded redactions (owner's rules R2, R3), and checks every checkpoint's signature and head, plus an
/// optional checkpoint kept off the server, which alone also catches a cut tail.
/// </summary>
/// <remarks>
/// The trail shows changes; it cannot stop whoever controls the server and its key from rewriting everything after the last
/// checkpoint kept off the server (AUDIT-R1 §3.2). <see cref="HelpText"/> says so for the admin.
/// </remarks>
/// <param name="store">Keeps the trail.</param>
/// <param name="checkpoints">Keeps the checkpoints.</param>
/// <param name="signer">Checks checkpoint signatures with the server's keys.</param>
public sealed class AuditVerifier(IAuditStore store, IAuditCheckpointStore checkpoints, IAuditSigner signer)
{
    /// <summary>How many entries one read fetches.</summary>
    public const int BatchSize = 1_000;

    /// <summary>The paragraph the admin reads next to the verification (CLI help; later the SSM page, AUD-04).</summary>
    public const string HelpText =
        "The audit trail is a hash chain with signed checkpoints: verification shows whether an entry was changed, removed, "
        + "reordered or cut off at the end. It cannot stop the owner of the server, who controls the machine and its key, from "
        + "rewriting the trail after the last checkpoint that left the server. A copy of a checkpoint kept somewhere else (taken "
        + "with 'audit checkpoint') is what makes the trail strong: verify against it later. Stratos never uploads checkpoints "
        + "anywhere by itself. An entry erased for privacy (GDPR) keeps its old hash and a record of the erasure; its original "
        + "content can no longer be proven.";

    /// <summary>Verifies the trail.</summary>
    /// <param name="external">A checkpoint kept off the server, or <c>null</c>.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The verification, intact or with the first broken sequence number and why; or
    /// <see cref="AuditErrors.CheckpointVersionUnknown"/> when a checkpoint has a form this server does not know.
    /// </returns>
    public async Task<Result<AuditVerification>> VerifyAsync(AuditCheckpoint? external = null, CancellationToken cancellationToken = default)
    {
        var signed = (await checkpoints.ReadAllAsync(cancellationToken).ConfigureAwait(false)).ToList();
        if (external is not null)
        {
            signed.Add(external);
        }

        if (signed.Find(checkpoint => checkpoint.SchemaVersion != AuditCheckpoints.SchemaVersion) is { } unknown)
        {
            return AuditErrors.CheckpointVersionUnknown(unknown.SchemaVersion);
        }

        var anchors = (await store.ReadAnchorsAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(anchor => anchor.AfterSeq);
        var walk = new Walk(signed.Select(checkpoint => checkpoint.Seq).ToHashSet());
        AuditEntry? previous = null;
        while (true)
        {
            var page = await store.ReadPageAsync(previous?.Seq ?? 0, BatchSize, cancellationToken).ConfigureAwait(false);
            if (page.Count == 0)
            {
                break;
            }

            foreach (var entry in page)
            {
                walk.Check(entry, previous, anchors);
                previous = entry;
            }
        }

        walk.ResolveRedactions();
        var lastSeq = Math.Max(previous?.Seq ?? 0, anchors.Count == 0 ? 0 : anchors.Keys.Max());
        var alarms = new List<AuditRedactionAlarm>();
        foreach (var checkpoint in signed.OrderBy(checkpoint => checkpoint.Seq))
        {
            CheckCheckpoint(checkpoint, walk, anchors, lastSeq, alarms);
        }

        return new AuditVerification(
            walk.FirstBreak is null, walk.FirstBreak?.Seq, walk.FirstBreak?.Reason, walk.EntriesChecked, previous?.Seq ?? 0, signed.Count,
            walk.RedactedSeqs.Count, alarms);
    }

    private void CheckCheckpoint(AuditCheckpoint checkpoint, Walk walk, Dictionary<long, AuditAnchor> anchors, long lastSeq, List<AuditRedactionAlarm> alarms)
    {
        if (checkpoint.ServerId != signer.ServerId
            || !signer.Verify(checkpoint.Algorithm, checkpoint.KeyId, AuditCheckpoints.SignedBytes(checkpoint), checkpoint.Signature))
        {
            walk.Break(checkpoint.Seq, AuditBreakReason.CheckpointSignatureInvalid);
            return;
        }

        if (checkpoint.Seq > lastSeq)
        {
            walk.Break(lastSeq + 1, AuditBreakReason.TailMissing);
            return;
        }

        // A purge removes only entries older than the shortest retention, and a checkpoint's entry is at most as old as the
        // checkpoint itself, so an anchor that stands in for it must come at least that long after the checkpoint. An earlier
        // one is a cut tail (or middle) hidden behind a forged anchor with the signed head hash (AUD-02c.1).
        var earliestPurgeMs = checkpoint.OccurredAtMs + (long)AuditRetentionPolicy.ShortestRetention.TotalMilliseconds;
        if (anchors.Values.Any(covering => covering.AfterSeq - covering.PurgedCount < checkpoint.Seq
            && checkpoint.Seq <= covering.AfterSeq
            && covering.CreatedAtMs < earliestPurgeMs))
        {
            walk.Break(checkpoint.Seq, AuditBreakReason.AnchorTooEarly);
            return;
        }

        // The head is checkable while its entry, or the anchor of the run that ended with it, is still stored; a checkpoint whose
        // entry a purge removed inside a run keeps only its signature check.
        var head = walk.HashesAt.TryGetValue(checkpoint.Seq, out var hash) ? hash
            : anchors.TryGetValue(checkpoint.Seq, out var anchor) ? anchor.PurgedHash
            : null;
        if (head is not null && !CryptographicOperations.FixedTimeEquals(head, checkpoint.HeadHash))
        {
            walk.Break(checkpoint.Seq, AuditBreakReason.CheckpointMismatch);
            return;
        }

        var redactedNow = walk.RedactedSeqs.Count(seq => seq <= checkpoint.Seq);
        if (redactedNow > checkpoint.RedactedCount)
        {
            alarms.Add(new AuditRedactionAlarm(checkpoint.Seq, checkpoint.RedactedCount, redactedNow));
        }
    }

    /// <summary>The state of one walk along the chain.</summary>
    /// <param name="wanted">The sequence numbers whose hashes the checkpoints need.</param>
    private sealed class Walk(HashSet<long> wanted)
    {
        private readonly List<(long Seq, byte[] Stored, byte[] Now)> _redacted = [];
        private readonly Dictionary<long, List<AuditRedactionRecord>> _records = [];

        public (long Seq, AuditBreakReason Reason)? FirstBreak { get; private set; }

        public Dictionary<long, byte[]> HashesAt { get; } = [];

        public List<long> RedactedSeqs { get; } = [];

        public long EntriesChecked { get; private set; }

        public void Break(long seq, AuditBreakReason reason)
        {
            if (FirstBreak is null || seq < FirstBreak.Value.Seq)
            {
                FirstBreak = (seq, reason);
            }
        }

        public void Check(AuditEntry entry, AuditEntry? previous, Dictionary<long, AuditAnchor> anchors)
        {
            EntriesChecked++;
            var boundary = previous?.Seq ?? 0;
            var link = ExpectedLink(entry.Seq, previous, anchors);
            if (link is null)
            {
                Break(boundary + 1, AuditBreakReason.EntriesMissing);
            }
            else if (!CryptographicOperations.FixedTimeEquals(link, entry.PrevHash))
            {
                Break(entry.Seq, AuditBreakReason.LinkBroken);
            }

            var now = AuditChain.ContentHash(entry);
            if (entry.Redacted)
            {
                RedactedSeqs.Add(entry.Seq);
                _redacted.Add((entry.Seq, entry.EntryHash, now));
            }
            else if (!CryptographicOperations.FixedTimeEquals(now, entry.EntryHash))
            {
                Break(entry.Seq, AuditBreakReason.EntryChanged);
            }
            else if (AuditRedaction.TryRead(entry, out var record))
            {
                // Only a record whose own entry verified counts, and only for an entry before it.
                if (record.Seq < entry.Seq)
                {
                    if (!_records.TryGetValue(record.Seq, out var list))
                    {
                        list = [];
                        _records[record.Seq] = list;
                    }

                    list.Add(record);
                }
            }

            if (wanted.Contains(entry.Seq))
            {
                HashesAt[entry.Seq] = entry.EntryHash;
            }
        }

        // A redacted entry verifies when its records, in chain order, lead from the stored hash to the hash of its content now.
        public void ResolveRedactions()
        {
            foreach (var (seq, stored, now) in _redacted)
            {
                if (!_records.TryGetValue(seq, out var records))
                {
                    Break(seq, AuditBreakReason.RedactionUnrecorded);
                    continue;
                }

                var expected = stored;
                foreach (var record in records)
                {
                    if (!CryptographicOperations.FixedTimeEquals(record.OldHash, expected))
                    {
                        expected = [];
                        break;
                    }

                    expected = record.NewHash;
                }

                if (expected.Length == 0 || !CryptographicOperations.FixedTimeEquals(expected, now))
                {
                    Break(seq, AuditBreakReason.RedactionMismatch);
                }
            }
        }

        // The hash an entry must link to, or null when entries before it are missing. After a purge the anchors must account
        // for the gap run by run, back to the previous stored entry (or to the start of the chain).
        private static byte[]? ExpectedLink(long seq, AuditEntry? previous, Dictionary<long, AuditAnchor> anchors)
        {
            var boundary = previous?.Seq ?? 0;
            if (seq == boundary + 1)
            {
                return previous?.EntryHash ?? AuditChain.GenesisHash;
            }

            if (!anchors.TryGetValue(seq - 1, out var last))
            {
                return null;
            }

            var cursor = last;
            while (true)
            {
                var before = cursor.AfterSeq - cursor.PurgedCount;
                if (before == boundary)
                {
                    return last.PurgedHash;
                }

                if (before < boundary || !anchors.TryGetValue(before, out cursor))
                {
                    return null;
                }
            }
        }
    }
}
