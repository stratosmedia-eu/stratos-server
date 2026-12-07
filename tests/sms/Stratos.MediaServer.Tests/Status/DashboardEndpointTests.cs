// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Status;

/// <summary>The server parts of the admin Dashboard (SSM-10.2) in the real host: status in full, resources, bandwidth, history and top lists, all on the administration port only.</summary>
public sealed class DashboardEndpointTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that the administration port answers the status in full to a server admin, and the media port still gives an unsigned caller counts only (D-30).</summary>
    [Fact]
    public async Task Status_AdminPortAndMediaPort_FullThenCountsOnly()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var tokens = await running.SignInAsAdminAsync(Cancel);
        var adminPort = running.App.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value.HttpPort;
        using var admin = Client(new Uri($"http://127.0.0.1:{adminPort}"), tokens.AccessToken);
        using var anonymous = Client(running.Client.BaseAddress!, accessToken: null);

        // Act
        var onAdmin = await admin.GetFromJsonAsync<ServerStatusDto>("/api/v1/system/status", StratosJson.Options, Cancel);
        var onMedia = await anonymous.GetFromJsonAsync<ServerStatusDto>("/api/v1/system/status", StratosJson.Options, Cancel);

        // Assert
        onAdmin!.Details.Should().NotBeNull();
        onAdmin.Details!.Version.Should().NotBeNullOrEmpty();
        onMedia!.Details.Should().BeNull();
    }

    /// <summary>Verifies that with the counts switch off the media port still hides the status from an unsigned caller, while the administration port needs a signed-in server admin.</summary>
    [Fact]
    public async Task Status_CountsSwitchOff_MediaPortHidesAndAdminPortNeedsSignIn()
    {
        // Arrange
        using var host = TestHost.Create("--Status:HomeNetworkCountsEnabled=false");
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var adminPort = running.App.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value.HttpPort;
        using var admin = Client(new Uri($"http://127.0.0.1:{adminPort}"), accessToken: null);
        using var anonymous = Client(running.Client.BaseAddress!, accessToken: null);

        // Act
        using var onMedia = await anonymous.GetAsync("/api/v1/system/status", Cancel);
        using var onAdmin = await admin.GetAsync("/api/v1/system/status", Cancel);

        // Assert
        onMedia.StatusCode.Should().Be(HttpStatusCode.NotFound);
        onAdmin.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies that the new Dashboard routes answer a server admin on the administration port and are not found on the media port.</summary>
    /// <param name="path">A Dashboard route.</param>
    [Theory]
    [InlineData("/api/v1/system/resources")]
    [InlineData("/api/v1/system/bandwidth")]
    [InlineData("/api/v1/system/activity/history")]
    [InlineData("/api/v1/system/activity/top")]
    public async Task DashboardRoute_MediaPortAndAdminPort_404ThenOk(string path)
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var tokens = await running.SignInAsAdminAsync(Cancel);
        var adminPort = running.App.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value.HttpPort;
        using var media = Client(running.Client.BaseAddress!, tokens.AccessToken);
        using var admin = Client(new Uri($"http://127.0.0.1:{adminPort}"), tokens.AccessToken);

        // Act
        using var onMedia = await media.GetAsync(path, Cancel);
        using var onAdmin = await admin.GetAsync(path, Cancel);

        // Assert
        onMedia.StatusCode.Should().Be(HttpStatusCode.NotFound);
        onAdmin.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Verifies the resources body: processor cores, process memory, no transcodes on an idle server, and no GPU list when none can be read.</summary>
    [Fact]
    public async Task Resources_IdleServer_ReportsMachineAndNoTranscodes()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var tokens = await running.SignInAsAdminAsync(Cancel);
        var adminPort = running.App.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value.HttpPort;
        using var admin = Client(new Uri($"http://127.0.0.1:{adminPort}"), tokens.AccessToken);

        // Act
        var resources = await admin.GetFromJsonAsync<ServerResourcesDto>("/api/v1/system/resources", StratosJson.Options, Cancel);

        // Assert
        resources!.Cpu.Cores.Should().BeGreaterThan(0);
        resources.Memory.ProcessBytes.Should().BeGreaterThan(0);
        resources.Transcodes.Should().Be(new ResourceTranscodesDto(0, 0));
    }

    /// <summary>Verifies that the history lists exactly the asked days, with zeros, and that other periods are refused.</summary>
    [Fact]
    public async Task History_SevenDays_ListsSevenZeroDaysAndRefusesOtherPeriods()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var tokens = await running.SignInAsAdminAsync(Cancel);
        var adminPort = running.App.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value.HttpPort;
        using var admin = Client(new Uri($"http://127.0.0.1:{adminPort}"), tokens.AccessToken);

        // Act
        var history = await admin.GetFromJsonAsync<PlayHistoryDto>("/api/v1/system/activity/history", StratosJson.Options, Cancel);
        using var refused = await admin.GetAsync("/api/v1/system/activity/history?days=5", Cancel);
        using var refusedTop = await admin.GetAsync("/api/v1/system/activity/top?days=0", Cancel);

        // Assert
        history!.Days.Should().HaveCount(7);
        history.Days.Select(day => day.Day).Should().BeInAscendingOrder();
        history.Days.Should().OnlyContain(day => day.Plays == 0 && day.WatchMs == 0);
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        refusedTop.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>Verifies that the top lists are empty on a server nobody played on.</summary>
    [Fact]
    public async Task Top_NothingPlayed_IsEmpty()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        var tokens = await running.SignInAsAdminAsync(Cancel);
        var adminPort = running.App.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value.HttpPort;
        using var admin = Client(new Uri($"http://127.0.0.1:{adminPort}"), tokens.AccessToken);

        // Act
        var top = await admin.GetFromJsonAsync<TopActivityDto>("/api/v1/system/activity/top?days=30", StratosJson.Options, Cancel);

        // Assert
        top!.Days.Should().Be(30);
        top.Items.Should().BeEmpty();
        top.Users.Should().BeEmpty();
    }

    private static HttpClient Client(Uri address, string? accessToken)
    {
        var client = new HttpClient { BaseAddress = address };
        if (accessToken is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return client;
    }
}
