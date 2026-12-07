// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Jobs;

/// <summary>An active administrator override on the background analysis schedule (TRK-05).</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<JobScheduleOverrideMode>))]
public enum JobScheduleOverrideMode
{
    /// <summary>Run analysis immediately outside scheduled windows until the chosen time or until the queue empties.</summary>
    RunNow,

    /// <summary>Pause all background analysis until the chosen time.</summary>
    Pause,
}
