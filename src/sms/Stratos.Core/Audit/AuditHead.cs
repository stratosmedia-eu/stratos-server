// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>The head of the audit chain, as a checkpoint signs it.</summary>
/// <param name="Seq">The sequence number of the newest entry (or of the newest anchor, when the newest entries were purged).</param>
/// <param name="Hash">Its 32-byte hash.</param>
/// <param name="RedactedCount">How many stored entries up to <paramref name="Seq"/> are redacted.</param>
public sealed record AuditHead(long Seq, byte[] Hash, int RedactedCount);
