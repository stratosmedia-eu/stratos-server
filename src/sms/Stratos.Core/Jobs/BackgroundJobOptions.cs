// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Jobs;

/// <summary>How the background job queue runs (TRK-01): the <c>Jobs</c> configuration section.</summary>
/// <remarks>Read once at start: a change takes effect after a restart.</remarks>
public sealed class BackgroundJobOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Jobs";

    /// <summary>Gets or sets how many jobs run at the same time, of all kinds together. Default 2; values below 1 count as 1.</summary>
    public int MaxConcurrentJobs { get; set; } = 2;

    /// <summary>
    /// Gets or sets how many jobs of a kind run at the same time, by kind (<c>Jobs:Concurrency:video.trickplay = 2</c>),
    /// in place of what the kind's handler asks for.
    /// </summary>
    public Dictionary<string, int> Concurrency { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets a value indicating whether analysis waits while a transcode runs. Default <c>true</c>: running analysis
    /// jobs go back to the queue, and only high-priority ones start until the last transcode ends.
    /// </summary>
    public bool PauseAnalysisWhileTranscoding { get; set; } = true;

    /// <summary>
    /// Gets or sets when quiet hours start, in the server's local time (<c>"18:00"</c>): analysis waits until they end.
    /// Quiet hours apply only when both ends are set; they may run past midnight.
    /// </summary>
    public TimeSpan? QuietHoursStart { get; set; }

    /// <summary>Gets or sets when quiet hours end, in the server's local time (<c>"23:30"</c>).</summary>
    public TimeSpan? QuietHoursEnd { get; set; }

    /// <summary>Gets or sets how often the queue looks for work it was not told about (a transcode that ended, a retry that came due). Default 2 seconds.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Gets or sets how long jobs that succeeded or failed stay in the list. Default 7 days.</summary>
    public TimeSpan KeepFinished { get; set; } = TimeSpan.FromDays(7);
}
