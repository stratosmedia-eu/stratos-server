// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Stratos.MediaServer.Status;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Status;

/// <summary>The health dashboard's routes (OPS-02): <c>/api/v1/system/health</c> and the diagnostics download, in the real host.</summary>
public sealed class HealthEndpointTests
{
    private const string GuestEmail = "guest@example.test";
    private const string GuestPassword = "Plava-Kruska-2027?";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that the admin reads every part, and that the relay is not configured (nothing is contacted).</summary>
    [Fact]
    public async Task Health_AsAdmin_ListsEveryPartAndNoRelay()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);

        // Act
        var health = await running.Client.GetFromJsonAsync<ServerHealthDto>("/api/v1/system/health", StratosJson.Options, Cancel);

        // Assert
        health!.Checks.Select(check => check.Key).Should().Contain(["database", "migrations", "ffmpeg", "storage", "jobs", "relay"]);
        health.Checks.Single(check => check.Key == "database").State.Should().Be(HealthState.Healthy);
        health.Checks.Single(check => check.Key == "relay").State.Should().Be(HealthState.NotConfigured);
        health.FailedJobs.Should().Be(0);
    }

    /// <summary>Verifies that a download of the bundle is a zip with the summary and configuration, and that the answer carries no secret-looking file.</summary>
    [Fact]
    public async Task Diagnostics_AsAdmin_DownloadsAZipWithTheSummary()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);

        // Act
        using var response = await running.Client.GetAsync("/api/v1/system/diagnostics", Cancel);
        await using var body = await response.Content.ReadAsStreamAsync(Cancel);
        using var zip = new ZipArchive(body, ZipArchiveMode.Read);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/zip");
        zip.Entries.Select(entry => entry.FullName).Should().Contain(["summary.txt", "configuration.txt"]);
        zip.Entries.Should().NotContain(entry => entry.FullName.EndsWith(".key", StringComparison.Ordinal) || entry.FullName.EndsWith(".db", StringComparison.Ordinal));
    }

    /// <summary>Verifies that only server admins read the health or download the bundle: a guest gets 403, no token 401.</summary>
    [Fact]
    public async Task HealthAndDiagnostics_NotServerAdmin_AreRefused()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        (await running.Client.PostAsJsonAsync("/api/v1/accounts", new CreateAccountRequest(GuestEmail, GuestPassword, "Gost"), StratosJson.Options, Cancel)).EnsureSuccessStatusCode();
        var login = new SignInRequest(GuestEmail, GuestPassword, new DeviceInfoDto(Guid.CreateVersion7(), "Phone", "SMP", "1.0"));
        using var signedIn = await running.NewClient().PostAsJsonAsync("/api/v1/auth/sign-in", login, StratosJson.Options, Cancel);
        var guest = (await signedIn.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;

        // Act
        var results = new List<HttpStatusCode>();
        foreach (var path in new[] { "/api/v1/system/health", "/api/v1/system/diagnostics" })
        {
            using var asGuest = new HttpRequestMessage(HttpMethod.Get, path);
            asGuest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", guest.AccessToken);
            results.Add((await running.NewClient().SendAsync(asGuest, Cancel)).StatusCode);
            results.Add((await running.NewClient().GetAsync(path, Cancel)).StatusCode);
        }

        // Assert
        results.Should().Equal(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies the free-space judgement: unreadable is degraded, below 100 MiB unhealthy, below 1 GiB degraded.</summary>
    /// <param name="data">Free bytes of the data volume.</param>
    /// <param name="cache">Free bytes of the cache volume.</param>
    /// <param name="expected">The expected state.</param>
    [Theory]
    [InlineData(null, null, HealthState.Degraded)]
    [InlineData(50L << 20, 100L << 30, HealthState.Unhealthy)]
    [InlineData(100L << 30, 500L << 20, HealthState.Degraded)]
    [InlineData(100L << 30, null, HealthState.Healthy)]
    public void StorageState_ByFreeSpace_JudgesTheLowerVolume(long? data, long? cache, HealthState expected) =>
        HealthQuery.StorageState(data, cache).Should().Be(expected);
}
