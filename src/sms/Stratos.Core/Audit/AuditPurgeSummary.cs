// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>What a purge did.</summary>
/// <param name="Deleted">How many entries were deleted.</param>
/// <param name="IpsTruncated">How many failed sign-ins lost their full source address.</param>
/// <param name="OldestDeletedMs">The occurrence time of the oldest deleted entry, or <c>null</c> when none was deleted.</param>
/// <param name="NewestDeletedMs">The occurrence time of the newest deleted entry, or <c>null</c> when none was deleted.</param>
public readonly record struct AuditPurgeSummary(int Deleted, int IpsTruncated, long? OldestDeletedMs, long? NewestDeletedMs);
