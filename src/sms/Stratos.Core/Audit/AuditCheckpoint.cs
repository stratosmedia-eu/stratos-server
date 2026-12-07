// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>
/// A signed note of the audit chain's head (D-33, AUDIT-R1 §3.2): kept in the database and, copied off the server, the proof
/// that the trail up to <paramref name="Seq"/> was not changed or cut later.
/// </summary>
/// <param name="Id">The row's identifier (UUIDv7); not signed.</param>
/// <param name="Seq">The sequence number of the chain head it signs.</param>
/// <param name="HeadHash">The 32-byte hash of that entry.</param>
/// <param name="OccurredAtMs">When it was signed, epoch milliseconds UTC.</param>
/// <param name="ServerId">The server that signed it.</param>
/// <param name="SchemaVersion">The version of the signed form (<see cref="AuditCheckpoints.SchemaVersion"/>).</param>
/// <param name="RedactedCount">How many entries up to <paramref name="Seq"/> were redacted when it was signed (owner's rule R4).</param>
/// <param name="Algorithm">The JOSE name of the signing algorithm.</param>
/// <param name="KeyId">The key ID of the signing key.</param>
/// <param name="Signature">The signature over <see cref="AuditCheckpoints.SignedBytes(AuditCheckpoint)"/>.</param>
public sealed record AuditCheckpoint(
    Guid Id,
    long Seq,
    byte[] HeadHash,
    long OccurredAtMs,
    Guid ServerId,
    int SchemaVersion,
    int RedactedCount,
    string Algorithm,
    string KeyId,
    byte[] Signature);
