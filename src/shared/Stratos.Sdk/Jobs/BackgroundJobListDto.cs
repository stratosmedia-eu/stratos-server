// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Jobs;

/// <summary>Paged background jobs with the current analysis pause status (<c>GET /api/v1/system/jobs</c>, TRK-01, TRK-05).</summary>
public sealed record BackgroundJobListDto
{
    /// <summary>Gets the jobs on this page.</summary>
    public IReadOnlyList<BackgroundJobDto> Items { get; init => field = value ?? []; } = [];

    /// <summary>Gets the 1-based page number.</summary>
    public required int Page { get; init; }

    /// <summary>Gets the page size.</summary>
    public required int PageSize { get; init; }

    /// <summary>Gets the total number of matching jobs across all pages.</summary>
    public required int TotalItems { get; init; }

    /// <summary>Gets the total number of pages.</summary>
    public required int TotalPages { get; init; }

    /// <summary>Gets why background analysis is paused right now, or <c>null</c> when analysis may run.</summary>
    public AnalysisPauseDto? Pause { get; init; }
}
