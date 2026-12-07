// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Audit;

namespace Stratos.Core.Database;

/// <summary>Works out the anchors a purge leaves (AUD-01), the same way for both database providers.</summary>
public static class AuditPurgeRuns
{
    /// <summary>Groups the entries a purge removes into runs of consecutive sequence numbers and makes one anchor per run.</summary>
    /// <param name="removed">The sequence number and hash of every entry removed, in sequence order.</param>
    /// <param name="nowMs">The time of the purge.</param>
    /// <returns>One anchor per run, holding the last removed entry's number and hash.</returns>
    public static IReadOnlyList<AuditAnchor> Anchors(IEnumerable<(long Seq, byte[] Hash)> removed, long nowMs)
    {
        ArgumentNullException.ThrowIfNull(removed);

        var anchors = new List<AuditAnchor>();
        long count = 0;
        (long Seq, byte[] Hash)? last = null;
        foreach (var entry in removed)
        {
            if (last is { } previous && entry.Seq != previous.Seq + 1)
            {
                anchors.Add(new AuditAnchor(previous.Seq, previous.Hash, (int)count, nowMs));
                count = 0;
            }

            last = entry;
            count++;
        }

        if (last is { } final)
        {
            anchors.Add(new AuditAnchor(final.Seq, final.Hash, (int)count, nowMs));
        }

        return anchors;
    }
}
