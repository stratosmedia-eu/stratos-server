// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>What an <see cref="AuditEventTypes.Redacted"/> entry says (owner's rule R3).</summary>
/// <param name="Seq">The sequence number of the entry that was redacted.</param>
/// <param name="Kind">Why (<see cref="AuditRedaction.Erasure"/>).</param>
/// <param name="OldHash">The hash of the entry's content before the change (computed as for the chain, with its stored link).</param>
/// <param name="NewHash">The hash of its content after the change.</param>
public sealed record AuditRedactionRecord(long Seq, string Kind, byte[] OldHash, byte[] NewHash);
