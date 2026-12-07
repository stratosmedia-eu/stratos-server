// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>Tests the start-up warning for a plugin port that no address of the server uses.</summary>
public sealed class OwnPortCheckTests
{
    /// <summary>Verifies that hand-configured addresses without the compat port give one warning that names the port and the setting.</summary>
    [Fact]
    public async Task Start_CompatEnabledAndNoAddressWithItsPort_WarnsOnce()
    {
        // Arrange
        var port = GetFreePort();

        // Act
        var warnings = await StartAndGetWarningsAsync($"--Plugins:jellyfin_compat:HttpPort={port}");

        // Assert
        var warning = warnings.Should().ContainSingle().Subject;
        warning.Should().Contain($"port {port}").And.Contain("Plugins:jellyfin_compat:HttpPort");
    }

    /// <summary>Verifies that addresses set with <c>Kestrel:Endpoints</c> (not <c>urls</c>) without the compat port give the same warning.</summary>
    [Fact]
    public async Task Start_CompatEnabledAndKestrelEndpointsWithoutItsPort_WarnsOnce()
    {
        // Arrange
        var port = GetFreePort();

        // Act
        var warnings = await StartAndGetWarningsAsync(
            "--Kestrel:Endpoints:Main:Url=http://127.0.0.1:0",
            $"--Plugins:jellyfin_compat:HttpPort={port}");

        // Assert
        var warning = warnings.Should().ContainSingle().Subject;
        warning.Should().Contain($"port {port}").And.Contain("Plugins:jellyfin_compat:HttpPort");
    }

    /// <summary>Verifies that an address with the compat port, written in any form the server accepts, silences the warning.</summary>
    /// <param name="address">The address in the form of the <c>urls</c> setting.</param>
    [Theory]
    [InlineData("http://127.0.0.1:{0}")]
    [InlineData("http://localhost:{0}")]
    public async Task Start_CompatEnabledAndAnAddressHasItsPort_DoesNotWarn(string address)
    {
        // Arrange
        var port = GetFreePort();

        // Act
        var warnings = await StartAndGetWarningsAsync(
            $"--urls=http://127.0.0.1:0;{string.Format(System.Globalization.CultureInfo.InvariantCulture, address, port)}",
            $"--Plugins:jellyfin_compat:HttpPort={port}");

        // Assert
        warnings.Should().BeEmpty();
    }

    /// <summary>Verifies that a disabled plugin needs no port and gives no warning.</summary>
    [Fact]
    public async Task Start_CompatDisabledAndNoAddressWithItsPort_DoesNotWarn()
    {
        // Arrange
        var port = GetFreePort();

        // Act
        var warnings = await StartAndGetWarningsAsync($"--Plugins:jellyfin_compat:HttpPort={port}", "--Plugins:jellyfin_compat:Enabled=false");

        // Assert
        warnings.Should().BeEmpty();
    }

    private static async Task<IReadOnlyList<string>> StartAndGetWarningsAsync(params string[] args)
    {
        using var logs = new CollectingLoggerProvider();
        using var host = TestHost.Create(args);
        host.Builder.Logging.AddProvider(logs);
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        return [.. logs.Entries.Where(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("Jellyfin-compatible", StringComparison.Ordinal)).Select(entry => entry.Message)];
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
