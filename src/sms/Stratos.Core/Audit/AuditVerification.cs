// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>The result of verifying the audit trail (AUD-02).</summary>
/// <param name="Intact">Whether the chain and every checkpoint verified.</param>
/// <param name="FirstBrokenSeq">The lowest sequence number where verification failed, when it did.</param>
/// <param name="Reason">Why it failed there, when it did.</param>
/// <param name="EntriesChecked">How many stored entries were checked.</param>
/// <param name="LastVerifiedSeq">The sequence number of the last entry checked (0 when there was none).</param>
/// <param name="CheckpointsChecked">How many checkpoints were checked, the external one included.</param>
/// <param name="RedactedCount">How many stored entries are redacted.</param>
/// <param name="Alarms">Checkpoints after which more entries were redacted (owner's rule R4).</param>
public sealed record AuditVerification(
    bool Intact,
    long? FirstBrokenSeq,
    AuditBreakReason? Reason,
    long EntriesChecked,
    long LastVerifiedSeq,
    int CheckpointsChecked,
    int RedactedCount,
    IReadOnlyList<AuditRedactionAlarm> Alarms);
