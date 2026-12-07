// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Diagnostics.HealthChecks;
using Stratos.MediaEngine.Ffmpeg;

namespace Stratos.MediaServer.Health;

/// <summary>
/// Reports whether FFmpeg was found. A missing FFmpeg is <b>degraded</b>, never unhealthy: the server still
/// runs and lists media without probing, so <c>/health/ready</c> keeps answering 200.
/// </summary>
/// <param name="ffmpeg">The FFmpeg found at start-up.</param>
internal sealed class FfmpegHealthCheck(IFfmpegProvider ffmpeg) : IHealthCheck
{
    /// <inheritdoc/>
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var discovery = await ffmpeg.GetAsync(cancellationToken).ConfigureAwait(false);
        return discovery.Status == FfmpegStatus.Available
            ? HealthCheckResult.Healthy(discovery.Message)
            : HealthCheckResult.Degraded(discovery.Message);
    }
}
