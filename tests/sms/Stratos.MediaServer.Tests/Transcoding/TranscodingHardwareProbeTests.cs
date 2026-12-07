// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Stratos.MediaServer.Transcoding;

namespace Stratos.MediaServer.Tests.Transcoding;

/// <summary>
/// Verifies the GPU probe is kept away from the tests unless <c>STRATOS_TEST_HW=1</c> opts in (GAPS #120): a laptop run must
/// never start VA-API or QSV through the real FFmpeg.
/// </summary>
public sealed class TranscodingHardwareProbeTests
{
    /// <summary>Verifies that a test host without the variable has no start-up GPU probe registered.</summary>
    [Fact]
    public async Task TestHost_WithoutHardwareVariable_HasNoStartupProbe()
    {
        Assert.SkipWhen(TestHost.HardwareAllowed, $"{TestHost.HardwareVariable}=1 keeps the start-up probe on purpose.");

        // Arrange
        using var host = TestHost.Create();

        // Act
        await using var app = host.Build();

        // Assert
        app.Services.GetServices<IHostedService>().OfType<TranscodingProbeScheduler>().Should().BeEmpty();
    }

    /// <summary>Verifies the real probe reports at least the software backend on this machine; it runs only with <c>STRATOS_TEST_HW=1</c>.</summary>
    [Fact]
    public async Task ProbeAsync_RealHardware_ReportsTheSoftwareBackend()
    {
        Assert.SkipUnless(TestHost.HardwareAllowed, $"Needs {TestHost.HardwareVariable}=1: the probe runs the real FFmpeg against this machine's GPU (GAPS #120).");

        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        var probe = running.App.Services.GetRequiredService<TranscodingCapabilityProbe>();

        // Act
        await probe.ProbeAsync(TestContext.Current.CancellationToken);

        // Assert
        probe.Get().Backends.Select(backend => backend.Name).Should().Contain("software");
    }
}
