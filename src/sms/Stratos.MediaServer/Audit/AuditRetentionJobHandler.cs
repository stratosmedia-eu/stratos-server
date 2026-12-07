// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Audit;
using Stratos.Plugin.Abstractions.Jobs;

namespace Stratos.MediaServer.Audit;

/// <summary>
/// Runs the audit retention (AUD-01) as a background job and signs a checkpoint after it (AUD-02); the job is not analysis, so
/// it does not wait for transcodes.
/// </summary>
/// <param name="retention">The retention run.</param>
/// <param name="checkpoints">Signs the checkpoint after the purge.</param>
internal sealed class AuditRetentionJobHandler(AuditRetention retention, AuditCheckpointWriter checkpoints) : IBackgroundJobHandler
{
    /// <summary>The kind of the job.</summary>
    public const string JobKind = "audit.retention";

    /// <inheritdoc/>
    public string Kind => JobKind;

    /// <inheritdoc/>
    public bool IsAnalysis => false;

    /// <inheritdoc/>
    public async Task<BackgroundJobResult> RunAsync(BackgroundJobContext context, CancellationToken cancellationToken)
    {
        await retention.RunAsync(cancellationToken).ConfigureAwait(false);
        await checkpoints.WriteAsync(cancellationToken).ConfigureAwait(false);
        return BackgroundJobResult.Success;
    }
}
