// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Playback;

/// <summary>The server settings of progress reporting (configuration section <c>Stratos:Progress</c>, PROG-01).</summary>
public sealed record ProgressOptions
{
    /// <summary>The configuration section.</summary>
    public const string SectionName = "Stratos:Progress";

    /// <summary>
    /// Gets how much of an item must have been watched, in percent of its duration, before it counts as played. The default is 90.
    /// </summary>
    public int PlayedAfterPercent { get; init; } = 90;

    /// <summary>
    /// Gets the position, in milliseconds, below which an item counts as not started: there is nothing to resume, and it is
    /// not in "Continue watching". The default is 2 minutes.
    /// </summary>
    public long MinResumeMs { get; init; } = 120_000;

    /// <summary>
    /// Gets the shortest time between two database writes of the same profile and item. Reports in between are kept in
    /// memory only (a client reports every few seconds). A report that pauses or ends playback is always written.
    /// The default is 10 seconds.
    /// </summary>
    public TimeSpan WriteInterval { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Gets the percentage within the range that makes sense (1 to 100).</summary>
    public int EffectivePlayedAfterPercent => Math.Clamp(PlayedAfterPercent, 1, 100);
}
