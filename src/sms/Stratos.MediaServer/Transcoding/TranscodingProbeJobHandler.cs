// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Jobs;

namespace Stratos.MediaServer.Transcoding;

/// <summary>Runs a hardware capability probe as a background job.</summary>
/// <param name="probe">The in-memory capability matrix and its FFmpeg probe.</param>
internal sealed class TranscodingProbeJobHandler(TranscodingCapabilityProbe probe) : IBackgroundJobHandler
{
    /// <summary>The kind of the job.</summary>
    public const string JobKind = "transcoding.probe";

    /// <inheritdoc/>
    public string Kind => JobKind;

    /// <inheritdoc/>
    public bool IsAnalysis => false;

    /// <inheritdoc/>
    public int MaxConcurrency => 1;

    /// <inheritdoc/>
    public async Task<BackgroundJobResult> RunAsync(BackgroundJobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        await probe.ProbeAsync(cancellationToken).ConfigureAwait(false);
        return BackgroundJobResult.Success;
    }
}
