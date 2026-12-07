// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Jobs.Backfill;

/// <summary>How the analysis backfill runs (GAPS #58): the <c>Jobs:Backfill</c> configuration section.</summary>
public sealed class AnalysisBackfillOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Jobs:Backfill";

    /// <summary>Gets or sets a value indicating whether the server looks for missing analysis by itself. Default <c>true</c>. The admin action works either way.</summary>
    public bool ScheduledEnabled { get; set; } = true;

    /// <summary>Gets or sets how many jobs one step queues, per analysis. Default 50.</summary>
    public int BatchSize { get; set; } = 50;

    /// <summary>Gets or sets the number of waiting jobs of an analysis above which the backfill queues no more. Default 100.</summary>
    public int MaxQueued { get; set; } = 100;

    /// <summary>Gets or sets how often the backfill takes a step. Default 30 seconds.</summary>
    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets or sets how long the scheduled backfill rests after it has looked at every item. Default 24 hours.</summary>
    public TimeSpan Rest { get; set; } = TimeSpan.FromHours(24);
}
