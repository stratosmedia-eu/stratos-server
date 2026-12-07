// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Jobs;

/// <summary>Current pause status for background analysis jobs (TRK-05).</summary>
/// <param name="Reason">Why analysis is paused.</param>
/// <param name="Until">
/// When the pause is expected to end in UTC (the manual pause deadline, or the start of the next scheduled window when known).
/// </param>
public sealed record AnalysisPauseDto(AnalysisPauseReason Reason, DateTimeOffset? Until = null);
