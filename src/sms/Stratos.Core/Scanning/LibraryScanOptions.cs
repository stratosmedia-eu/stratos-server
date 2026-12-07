// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Scanning;

/// <summary>The server settings of the library scan (configuration section <c>Stratos:Scan</c>).</summary>
public sealed record LibraryScanOptions
{
    /// <summary>The configuration section.</summary>
    public const string SectionName = "Stratos:Scan";

    /// <summary>
    /// Gets how long an item whose file is missing is kept before it is deleted with its watch history (LIB-03.3). The
    /// default is 7 days: long enough for a NAS that is switched off over a holiday.
    /// </summary>
    public TimeSpan MissingGracePeriod { get; init; } = TimeSpan.FromDays(7);

    /// <summary>
    /// Gets the share of a root's items that may go missing in one scan before the scan treats the root as offline
    /// instead (LIB-03.6, the mass-missing guard). The default is 0.2 (20 %).
    /// </summary>
    public double MassMissingShare { get; init; } = 0.2;

    /// <summary>
    /// Gets how many items must go missing at once, besides <see cref="MassMissingShare"/>, before the guard holds a scan
    /// back. A root whose every item went missing is always held back. The default is 10, so that deleting one film from a
    /// small library is not mistaken for an unmounted share.
    /// </summary>
    public int MassMissingMinimum { get; init; } = 10;

    /// <summary>Gets how many times a stage is retried for one item before it waits for the next full scan. The default is 5.</summary>
    public int MaxStageAttempts { get; init; } = 5;

    /// <summary>Gets the wait before the first retry of a failed stage; it doubles with every failure. The default is 1 minute.</summary>
    public TimeSpan StageRetryDelay { get; init; } = TimeSpan.FromMinutes(1);
}
