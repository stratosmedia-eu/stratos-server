// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Jobs;

/// <summary>Why analysis jobs wait now (TRK-01.2, TRK-05).</summary>
public enum AnalysisPause
{
    /// <summary>They do not wait.</summary>
    None,

    /// <summary>A transcode runs.</summary>
    Transcoding,

    /// <summary>The server's local time is outside all scheduled analysis windows.</summary>
    OutsideSchedule,

    /// <summary>A server administrator paused background analysis until a chosen time.</summary>
    PausedUntil,
}
