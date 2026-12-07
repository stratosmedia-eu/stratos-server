// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Jobs;

/// <summary>Request body for <c>POST /api/v1/system/jobs/run-now</c> (TRK-05).</summary>
/// <param name="Until">When the override ends in UTC, or <c>null</c> to run until the analysis queue is empty.</param>
public sealed record RunNowRequest(DateTimeOffset? Until = null);
