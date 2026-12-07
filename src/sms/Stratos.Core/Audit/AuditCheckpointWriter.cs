// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Ids;

namespace Stratos.Core.Audit;

/// <summary>
/// Signs checkpoints of the audit chain's head (AUD-02): when one is due (every <see cref="EveryEntries"/> entries or every
/// <see cref="Every"/>), and on demand at server stop, after a purge, and for the admin's off-server copy.
/// </summary>
/// <param name="store">Keeps the trail.</param>
/// <param name="checkpoints">Keeps the checkpoints.</param>
/// <param name="signer">The checkpoint key.</param>
/// <param name="ids">Makes checkpoint IDs.</param>
/// <param name="time">The clock.</param>
public sealed class AuditCheckpointWriter(IAuditStore store, IAuditCheckpointStore checkpoints, IAuditSigner signer, IIdGenerator ids, TimeProvider time)
{
    /// <summary>How many new entries make a checkpoint due.</summary>
    public const int EveryEntries = 1_000;

    /// <summary>How long after the last checkpoint new entries make one due.</summary>
    public static readonly TimeSpan Every = TimeSpan.FromHours(1);

    /// <summary>Signs the head of the chain when it moved since the newest checkpoint.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The new checkpoint, or <c>null</c> when the newest one already covers the head (or nothing was ever written).</returns>
    public Task<AuditCheckpoint?> WriteAsync(CancellationToken cancellationToken = default) => WriteAsync(onlyWhenDue: false, cancellationToken);

    /// <summary>Signs the head of the chain when a checkpoint is due.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The new checkpoint, or <c>null</c> when none was due.</returns>
    public Task<AuditCheckpoint?> WriteIfDueAsync(CancellationToken cancellationToken = default) => WriteAsync(onlyWhenDue: true, cancellationToken);

    private async Task<AuditCheckpoint?> WriteAsync(bool onlyWhenDue, CancellationToken cancellationToken)
    {
        var head = await store.ReadHeadAsync(cancellationToken).ConfigureAwait(false);
        if (head is null)
        {
            return null;
        }

        var latest = await checkpoints.ReadLatestAsync(cancellationToken).ConfigureAwait(false);
        if (latest is not null && latest.Seq >= head.Seq)
        {
            return null;
        }

        var nowMs = time.GetUtcNow().ToUnixTimeMilliseconds();
        if (onlyWhenDue && latest is not null && head.Seq - latest.Seq < EveryEntries && nowMs - latest.OccurredAtMs < (long)Every.TotalMilliseconds)
        {
            return null;
        }

        var checkpoint = AuditCheckpoints.Sign(ids.NewId(), head, nowMs, signer);
        return await checkpoints.AddAsync(checkpoint, cancellationToken).ConfigureAwait(false) ? checkpoint : null;
    }
}
