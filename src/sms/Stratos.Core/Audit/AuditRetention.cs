// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;

namespace Stratos.Core.Audit;

/// <summary>
/// The retention run (D-33): deletes whole entries past their retention, shortens the address of old failed sign-ins, and
/// writes its own basic entry with the counts and the date range.
/// </summary>
/// <param name="store">Keeps the trail.</param>
/// <param name="writer">Writes the run's own entry.</param>
/// <param name="policy">The retention settings.</param>
/// <param name="time">The clock.</param>
public sealed class AuditRetention(IAuditStore store, IAuditWriter writer, AuditRetentionPolicy policy, TimeProvider time)
{
    /// <summary>Runs the retention once.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>What the purge did.</returns>
    public async Task<AuditPurgeSummary> RunAsync(CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var summary = await store.PurgeAsync(policy.CutoffsAt(now), now.ToUnixTimeMilliseconds(), cancellationToken).ConfigureAwait(false);

        var details = JsonSerializer.Serialize(new
        {
            deleted = summary.Deleted,
            ipsTruncated = summary.IpsTruncated,
            oldestMs = summary.OldestDeletedMs,
            newestMs = summary.NewestDeletedMs,
        });
        await writer.WriteAsync(
            AuditTrail.Basic, AuditEventTypes.RetentionPurged, AuditResult.Success, AuditActorKind.System,
            new AuditWriteOptions { DetailsJson = details }, cancellationToken).ConfigureAwait(false);
        return summary;
    }
}
