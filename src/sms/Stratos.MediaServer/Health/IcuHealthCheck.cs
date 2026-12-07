// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Stratos.MediaServer.Health;

/// <summary>
/// Reports whether the process uses ICU for text comparison. Without it (invariant globalization, typically a container
/// image without <c>libicu</c>) titles sort in byte order instead of the language's alphabet: <b>degraded</b>, never
/// unhealthy, because everything else works (REL-01.1).
/// </summary>
/// <param name="isInvariant">Whether ICU is off; <c>null</c> reads the runtime switch.</param>
internal sealed class IcuHealthCheck(bool? isInvariant = null) : IHealthCheck
{
    /// <summary>The runtime switch that turns ICU off (<c>InvariantGlobalization</c>, <c>DOTNET_SYSTEM_GLOBALIZATION_INVARIANT</c>).</summary>
    private const string InvariantSwitch = "System.Globalization.Invariant";

    /// <inheritdoc/>
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult((isInvariant ?? IsInvariant())
            ? HealthCheckResult.Degraded(
                "ICU is not in use (invariant globalization): titles sort in byte order, not in the alphabet of the language. "
                + "Install libicu and turn InvariantGlobalization off (the official Docker image already has it).")
            : HealthCheckResult.Healthy("ICU is in use."));

    private static bool IsInvariant() =>
        AppContext.TryGetSwitch(InvariantSwitch, out var enabled) && enabled;
}
