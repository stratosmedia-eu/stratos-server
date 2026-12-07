// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Jobs;

/// <summary>The kind of temporary override active on the background analysis schedule (TRK-05).</summary>
public enum JobScheduleOverrideKind
{
    /// <summary>No override is active; scheduled windows apply.</summary>
    None,

    /// <summary>Run analysis outside scheduled windows until a chosen time or until the queue empties.</summary>
    RunNow,

    /// <summary>Pause all background analysis until a chosen time.</summary>
    Pause,
}
