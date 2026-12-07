// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Scanning;

/// <summary>
/// When an item whose metadata lookup found nothing is tried again (GAPS #101): after 1 hour, then 6 hours, then 24 hours,
/// and daily after that, up to <see cref="MaxAttempts"/> tries. A manual refresh starts the count again.
/// </summary>
public static class MetadataRetrySchedule
{
    /// <summary>Gets how many unmatched lookups an item gets before it waits for a manual refresh. The default is 30 (about a month).</summary>
    public const int MaxAttempts = 30;

    private static readonly TimeSpan[] _steps = [TimeSpan.FromHours(1), TimeSpan.FromHours(6), TimeSpan.FromHours(24)];

    /// <summary>Gets the wait after an unmatched lookup.</summary>
    /// <param name="attempts">How many lookups have found nothing so far, this one included (1 or more).</param>
    /// <returns>1 hour after the first, 6 hours after the second, 24 hours after every later one.</returns>
    public static TimeSpan Delay(int attempts) => _steps[Math.Clamp(attempts, 1, _steps.Length) - 1];

    /// <summary>Gets when the next lookup is due.</summary>
    /// <param name="now">The current time.</param>
    /// <param name="attempts">How many lookups have found nothing so far, this one included.</param>
    /// <returns>The time of the next try, or <c>null</c> when <paramref name="attempts"/> reached <see cref="MaxAttempts"/>.</returns>
    public static DateTimeOffset? NextAttemptAt(DateTimeOffset now, int attempts) =>
        attempts >= MaxAttempts ? null : now + Delay(attempts);
}
