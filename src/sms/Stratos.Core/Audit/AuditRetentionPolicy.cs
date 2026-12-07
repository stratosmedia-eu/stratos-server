// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Audit;

/// <summary>
/// How long the trail keeps entries (D-33, AUDIT-R1 §4.2). Immutable; <see cref="Create"/> is the only way to get a
/// non-default instance, so the values are always inside their ranges.
/// </summary>
public sealed record AuditRetentionPolicy
{
    /// <summary>The default: 365 days basic, 30 days for a full failed-sign-in address, 30 days extended, 14 days downloads.</summary>
    public static AuditRetentionPolicy Default { get; } = new(365, 30, 30, 14);

    /// <summary>The fewest days basic entries can be kept.</summary>
    public const int MinBasicDays = 180;

    /// <summary>The fewest days extended entries can be kept.</summary>
    public const int MinExtendedDays = 7;

    /// <summary>The fewest days download entries can be kept.</summary>
    public const int MinDownloadsDays = 7;

    /// <summary>
    /// Gets the youngest an entry can be when a purge deletes it, whatever the settings: the lowest bound of every kind of
    /// entry that is deleted whole. The verifier uses it to refuse a purge anchor that is too early to be real (AUD-02c.1).
    /// </summary>
    public static TimeSpan ShortestRetention { get; } = TimeSpan.FromDays(Math.Min(MinBasicDays, Math.Min(MinExtendedDays, MinDownloadsDays)));

    private AuditRetentionPolicy(int basicDays, int failedSignInIpDays, int extendedDays, int downloadsDays)
    {
        BasicDays = basicDays;
        FailedSignInIpDays = failedSignInIpDays;
        ExtendedDays = extendedDays;
        DownloadsDays = downloadsDays;
    }

    /// <summary>Gets how many days basic entries are kept (180 days to 7 years).</summary>
    public int BasicDays { get; }

    /// <summary>Gets how many days a failed sign-in keeps its full source address (14 to 90).</summary>
    public int FailedSignInIpDays { get; }

    /// <summary>Gets how many days extended entries are kept (7 to 90).</summary>
    public int ExtendedDays { get; }

    /// <summary>Gets how many days download entries are kept (7 to 30).</summary>
    public int DownloadsDays { get; }

    /// <summary>Validates and builds a policy.</summary>
    /// <param name="basicDays">Basic entries, 180 to 2555.</param>
    /// <param name="failedSignInIpDays">Full address of failed sign-ins, 14 to 90.</param>
    /// <param name="extendedDays">Extended entries, 7 to 90.</param>
    /// <param name="downloadsDays">Download entries, 7 to 30.</param>
    /// <returns>The policy, or an <see cref="AuditErrors.InvalidRetention"/> error naming the value out of range.</returns>
    public static Result<AuditRetentionPolicy> Create(int basicDays, int failedSignInIpDays, int extendedDays, int downloadsDays)
    {
        if (basicDays is < MinBasicDays or > 2555)
        {
            return AuditErrors.InvalidRetention("basicDays", MinBasicDays, 2555);
        }

        if (failedSignInIpDays is < 14 or > 90)
        {
            return AuditErrors.InvalidRetention("failedSignInIpDays", 14, 90);
        }

        if (extendedDays is < MinExtendedDays or > 90)
        {
            return AuditErrors.InvalidRetention("extendedDays", MinExtendedDays, 90);
        }

        if (downloadsDays is < MinDownloadsDays or > 30)
        {
            return AuditErrors.InvalidRetention("downloadsDays", MinDownloadsDays, 30);
        }

        return new AuditRetentionPolicy(basicDays, failedSignInIpDays, extendedDays, downloadsDays);
    }

    /// <summary>Works out the cutoff moments for a given time.</summary>
    /// <param name="now">The moment.</param>
    /// <returns>The cutoffs.</returns>
    public AuditPurgeCutoffs CutoffsAt(DateTimeOffset now) => new(
        now.AddDays(-BasicDays).ToUnixTimeMilliseconds(),
        now.AddDays(-ExtendedDays).ToUnixTimeMilliseconds(),
        now.AddDays(-DownloadsDays).ToUnixTimeMilliseconds(),
        now.AddDays(-FailedSignInIpDays).ToUnixTimeMilliseconds());
}
