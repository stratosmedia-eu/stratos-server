// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>
/// More entries up to a checkpoint are redacted now than when it was signed (owner's rule R4). Not a break by itself (an erasure
/// redacts entries legitimately, and each is recorded), but the admin should know the trail lost content since then.
/// </summary>
/// <param name="CheckpointSeq">The checkpoint's sequence number.</param>
/// <param name="SignedCount">How many entries were redacted when it was signed.</param>
/// <param name="CurrentCount">How many are redacted now.</param>
public sealed record AuditRedactionAlarm(long CheckpointSeq, int SignedCount, int CurrentCount);
