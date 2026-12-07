// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>One stored entry of the audit trail: a draft plus its place in the hash chain (AUDIT-R1 §4.3).</summary>
/// <param name="Seq">The sequence number, unique and gapless while nothing is purged.</param>
/// <param name="Draft">What the caller said.</param>
/// <param name="PrevHash">The 32-byte hash of the entry before (zeros for the first entry ever).</param>
/// <param name="EntryHash">The 32-byte hash of this entry, kept as written even after redaction.</param>
/// <param name="Redacted">
/// Whether personal fields were rewritten by an erasure; the stored hash is kept and no longer matches the content. Such an entry
/// verifies only with matching <see cref="AuditEventTypes.Redacted"/> entries (owner's rule R3, <see cref="AuditRedaction"/>).
/// </param>
/// <param name="SchemaVersion">The version of the canonical form the hash was made with.</param>
public sealed record AuditEntry(long Seq, AuditEntryDraft Draft, byte[] PrevHash, byte[] EntryHash, bool Redacted, int SchemaVersion);
