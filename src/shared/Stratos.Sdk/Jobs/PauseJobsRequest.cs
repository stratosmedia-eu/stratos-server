// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Jobs;

/// <summary>Request body for <c>POST /api/v1/system/jobs/pause</c> (TRK-05).</summary>
/// <param name="Until">When the manual pause ends in UTC; must be in the future.</param>
public sealed record PauseJobsRequest(DateTimeOffset Until);
