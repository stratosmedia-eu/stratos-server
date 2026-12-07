// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Net;
using Stratos.Plugin.Video.Metadata.Tmdb;

namespace Stratos.Plugin.Video.Tests.Metadata.Tmdb;

/// <summary>Tests that the TMDb client, as registered, connects through the address guard (SEC-03.2).</summary>
public sealed class TmdbAddressGuardTests
{
    /// <summary>
    /// Verifies that a <c>BaseUrl</c> pointing at the loopback interface is refused and never contacted,
    /// using the handler the registration installs (nothing replaced).
    /// </summary>
    [Fact]
    public async Task GetAsync_BaseUrlOnLoopback_IsUnavailableAndNeverContacted()
    {
        // Arrange
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var settings = new Dictionary<string, string?>
        {
            ["Tmdb:ApiKey"] = TmdbTestHost.FakeKey,
            ["Tmdb:BaseUrl"] = $"https://127.0.0.1:{port}/3/",
            ["Tmdb:MaxRetries"] = "0",
        };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddTmdbMetadata(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        await using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<TmdbClient>();

        // Act
        var response = await client.GetAsync<JsonObject>("movie/900001", TestContext.Current.CancellationToken);

        // Assert
        response.Outcome.Should().Be(TmdbOutcome.Unavailable);
        response.Reason.Should().Contain(NetErrors.AddressBlockedCode);
        listener.Pending().Should().BeFalse("no connection was attempted");
    }
}
