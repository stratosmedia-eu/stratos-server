// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>The moments before which entries go (epoch milliseconds UTC), worked out from the retention settings.</summary>
/// <param name="BasicBeforeMs">Basic entries older than this are deleted.</param>
/// <param name="ExtendedBeforeMs">Extended entries other than downloads older than this are deleted.</param>
/// <param name="DownloadsBeforeMs">Download entries (<see cref="AuditEventTypes.ItemDownloaded"/>) older than this are deleted.</param>
/// <param name="FailedSignInIpBeforeMs">Failed sign-ins older than this lose the full source address (it becomes the truncated form).</param>
public readonly record struct AuditPurgeCutoffs(long BasicBeforeMs, long ExtendedBeforeMs, long DownloadsBeforeMs, long FailedSignInIpBeforeMs);
