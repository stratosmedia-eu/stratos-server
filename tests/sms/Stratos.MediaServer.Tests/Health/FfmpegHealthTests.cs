// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using NSubstitute;
using Stratos.MediaEngine.Ffmpeg;
using Stratos.MediaServer.Health;

namespace Stratos.MediaServer.Tests.Health;

/// <summary>Tests that a missing FFmpeg is a health note and never stops the server.</summary>
public sealed class FfmpegHealthTests
{
    private static FfmpegDiscovery Missing() => new(FfmpegStatus.NotFound, "FFmpeg was not found.", null);

    /// <summary>Verifies that the server starts and answers <c>/health/ready</c> with 200 when FFmpeg is missing.</summary>
    [Fact]
    public async Task Ready_FfmpegMissing_ServerRunsAndReturns200()
    {
        // Arrange
        using var host = TestHost.Create();
        var provider = Substitute.For<IFfmpegProvider>();
        provider.GetAsync(Arg.Any<CancellationToken>()).Returns(Missing());
        host.Builder.Services.AddSingleton(provider);
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        await StratosHost.MigrateAsync(running.App, TestContext.Current.CancellationToken);

        // Act
        var response = await running.Client.GetAsync("/health/ready", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be("Degraded");
    }

    /// <summary>Verifies that the health entry for a missing FFmpeg is degraded and carries the note.</summary>
    [Fact]
    public async Task CheckHealthAsync_FfmpegMissing_IsDegradedWithNote()
    {
        // Arrange
        var provider = Substitute.For<IFfmpegProvider>();
        provider.GetAsync(Arg.Any<CancellationToken>()).Returns(Missing());

        // Act
        var result = await new FfmpegHealthCheck(provider).CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(HealthStatus.Degraded);
        result.Description.Should().Be("FFmpeg was not found.");
    }

    /// <summary>Verifies that a working FFmpeg is reported healthy with its version in the note.</summary>
    [Fact]
    public async Task CheckHealthAsync_FfmpegAvailable_IsHealthyWithVersionNote()
    {
        // Arrange
        var provider = Substitute.For<IFfmpegProvider>();
        var capabilities = new FfmpegCapabilities(new HashSet<string>(), new HashSet<string>(), []);
        var toolchain = new FfmpegToolchain("/usr/bin/ffmpeg", "/usr/bin/ffprobe", "path", "6.1.1", capabilities);
        provider.GetAsync(Arg.Any<CancellationToken>()).Returns(new FfmpegDiscovery(FfmpegStatus.Available, "FFmpeg 6.1.1 (path).", toolchain));

        // Act
        var result = await new FfmpegHealthCheck(provider).CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

        // Assert
        result.Status.Should().Be(HealthStatus.Healthy);
        result.Description.Should().Contain("6.1.1");
    }
}
