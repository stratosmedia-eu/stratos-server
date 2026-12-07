// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>Why the audit trail failed verification (AUD-02).</summary>
public enum AuditBreakReason
{
    /// <summary>An unredacted entry's content no longer matches its stored hash: a field was changed.</summary>
    EntryChanged,

    /// <summary>An entry's stored link is not the hash of the entry before it: entries were reordered or replaced.</summary>
    LinkBroken,

    /// <summary>Entries are missing and no purge anchor accounts for them: entries were deleted.</summary>
    EntriesMissing,

    /// <summary>An entry is marked redacted, but no <see cref="AuditEventTypes.Redacted"/> entry records it (owner's rule R3).</summary>
    RedactionUnrecorded,

    /// <summary>An entry's redaction records do not lead from its stored hash to what it holds now: it was changed after the redaction.</summary>
    RedactionMismatch,

    /// <summary>A checkpoint's signature does not verify with a key of this server, or it names another server.</summary>
    CheckpointSignatureInvalid,

    /// <summary>A checkpoint signed a different hash for its entry than the chain holds now.</summary>
    CheckpointMismatch,

    /// <summary>A checkpoint signed entries the chain no longer has at its end: the tail was cut.</summary>
    TailMissing,

    /// <summary>
    /// A purge anchor stands in for a checkpoint's entry, but it was made too soon after the checkpoint for a real purge to
    /// have removed that entry (AUD-02c.1): the entries were deleted by hand and the anchor forged.
    /// </summary>
    AnchorTooEarly,
}
