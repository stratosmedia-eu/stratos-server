// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Diagnostics.HealthChecks;
using Stratos.MediaServer.Health;

namespace Stratos.MediaServer.Tests.Health;

/// <summary>Tests the start-up note about missing ICU (REL-01.1).</summary>
public sealed class IcuHealthTests
{
    /// <summary>Verifies that invariant globalization is reported as degraded, with the way to fix it.</summary>
    [Fact]
    public async Task CheckHealthAsync_InvariantGlobalization_IsDegradedWithNote()
    {
        // Act
        var result = await new IcuHealthCheck(isInvariant: true).CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(HealthStatus.Degraded);
        result.Description.Should().Contain("libicu");
    }

    /// <summary>Verifies that a process with ICU is healthy.</summary>
    [Fact]
    public async Task CheckHealthAsync_IcuInUse_IsHealthy()
    {
        // Act
        var result = await new IcuHealthCheck(isInvariant: false).CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(HealthStatus.Healthy);
    }
}
