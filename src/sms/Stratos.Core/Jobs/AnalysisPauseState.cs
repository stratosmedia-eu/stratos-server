// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Jobs;

namespace Stratos.Core.Jobs;

/// <summary>The evaluated pause status for background analysis jobs (TRK-05).</summary>
/// <param name="Reason">Why analysis waits, or <see cref="AnalysisPause.None"/>.</param>
/// <param name="Until">When the pause ends in UTC (manual pause deadline or next window start), if known.</param>
public sealed record AnalysisPauseState(AnalysisPause Reason, DateTimeOffset? Until = null)
{
    /// <summary>Gets the active (not paused) state.</summary>
    public static AnalysisPauseState Active { get; } = new(AnalysisPause.None);

    /// <summary>Gets a value indicating whether background analysis is currently paused.</summary>
    public bool IsPaused => Reason != AnalysisPause.None;

    /// <summary>Converts this state to the API DTO, or <c>null</c> when analysis is not paused.</summary>
    /// <returns>The DTO when paused; otherwise <c>null</c>.</returns>
    public AnalysisPauseDto? ToDto() => Reason switch
    {
        AnalysisPause.None => null,
        AnalysisPause.Transcoding => new AnalysisPauseDto(AnalysisPauseReason.Transcoding),
        AnalysisPause.OutsideSchedule => new AnalysisPauseDto(AnalysisPauseReason.OutsideWindow, Until),
        AnalysisPause.PausedUntil => new AnalysisPauseDto(AnalysisPauseReason.PausedUntil, Until),
        _ => null,
    };
}
