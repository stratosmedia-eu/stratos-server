// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Jobs;

/// <summary>Request body for <c>PUT /api/v1/system/jobs/schedule</c> (TRK-05).</summary>
public sealed record UpdateJobScheduleRequest
{
    /// <summary>Gets the allowed local-time windows. An empty list allows no analysis at all; <c>00:00</c> to <c>00:00</c> is a whole day.</summary>
    public IReadOnlyList<JobScheduleWindowDto> Windows { get; init => field = value ?? []; } = [];

    /// <summary>Gets how many background analysis jobs may run concurrently (1 to 16).</summary>
    public required int MaxConcurrentAnalysisJobs { get; init; }

    /// <summary>Gets whether background analysis runs FFmpeg at lower OS priority.</summary>
    public required bool LowPriorityFfmpeg { get; init; }
}
