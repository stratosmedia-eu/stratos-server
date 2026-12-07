// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Audit;

/// <summary>Keeps the signed checkpoints of the audit chain (AUD-02). Append-only: a checkpoint is never changed or deleted.</summary>
public interface IAuditCheckpointStore
{
    /// <summary>Adds a checkpoint unless one for the same sequence number exists already.</summary>
    /// <param name="checkpoint">The signed checkpoint.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when it was added, <c>false</c> when a checkpoint for its sequence number was there.</returns>
    Task<bool> AddAsync(AuditCheckpoint checkpoint, CancellationToken cancellationToken = default);

    /// <summary>Reads the newest checkpoint.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The checkpoint with the highest sequence number, or <c>null</c> when there is none.</returns>
    Task<AuditCheckpoint?> ReadLatestAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads every checkpoint, for verification.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The checkpoints by sequence number.</returns>
    Task<IReadOnlyList<AuditCheckpoint>> ReadAllAsync(CancellationToken cancellationToken = default);
}
