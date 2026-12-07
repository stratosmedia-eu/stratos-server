// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>
/// The note a purge leaves where it removed a run of entries: the last removed entry's number and hash. The entry after the gap
/// has that hash as its <c>prev_hash</c>, so the rest of the chain still verifies from this anchor.
/// </summary>
/// <param name="AfterSeq">The sequence number of the last removed entry of the run.</param>
/// <param name="PurgedHash">The hash of that entry.</param>
/// <param name="PurgedCount">How many entries the run held.</param>
/// <param name="CreatedAtMs">When the purge ran, epoch milliseconds UTC.</param>
public sealed record AuditAnchor(long AfterSeq, byte[] PurgedHash, int PurgedCount, long CreatedAtMs);
