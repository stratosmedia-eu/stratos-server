// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Stratos.MediaServer.Intro;

/// <summary>Reports whether <c>fpcalc</c> is installed: degraded, with a note, when it is not (intro detection is off, the rest works).</summary>
/// <param name="fpcalc">The fingerprint tool.</param>
internal sealed class FpcalcHealthCheck(IFpcalc fpcalc) : IHealthCheck
{
    /// <inheritdoc/>
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(fpcalc.IsAvailable()
            ? HealthCheckResult.Healthy("fpcalc (Chromaprint) is installed.")
            : HealthCheckResult.Degraded(IntroErrors.FpcalcMissing.Message));
}
