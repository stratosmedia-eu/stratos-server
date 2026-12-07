// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Libraries;

/// <summary>The answer of <c>GET /api/v1/libraries/{id}/scan</c>. Kept in memory: it is gone after a server restart.</summary>
/// <param name="IsRunning">Whether a scan of the library runs now.</param>
/// <param name="LastFinishedAt">When the last scan since the server started ended, or <c>null</c> if none did.</param>
/// <param name="LastSummary">What that scan did. <c>null</c> when none finished or the last one failed.</param>
/// <param name="LastError">The error code of the last scan when it failed (for example <c>scan.noScanner</c>); otherwise <c>null</c>.</param>
public sealed record ScanStatusDto(bool IsRunning, DateTimeOffset? LastFinishedAt = null, ScanSummaryDto? LastSummary = null, string? LastError = null);
