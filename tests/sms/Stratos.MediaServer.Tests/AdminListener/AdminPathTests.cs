// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Microsoft.AspNetCore.Builder;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.AdminListener;

/// <summary>The admin door (SEC-08.4): <c>/admin</c> only while the setup is open, then a path the admin chose.</summary>
public sealed class AdminPathTests : IDisposable
{
    private readonly string _appDir = Path.Combine(Path.GetTempPath(), "stratos-tests", "door-" + Guid.CreateVersion7().ToString("N"));
    private readonly List<TestHost> _hosts = [];

    /// <summary>Writes a one-file admin app.</summary>
    public AdminPathTests()
    {
        Directory.CreateDirectory(_appDir);
        File.WriteAllText(Path.Combine(_appDir, "index.html"), "<title>admin</title>");
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var host in _hosts)
        {
            host.Dispose();
        }

        Directory.Delete(_appDir, recursive: true);
    }

    /// <summary>Verifies the rules: shape, length, and the common names (built in and configured), any case.</summary>
    /// <param name="path">The path the admin typed.</param>
    /// <param name="expected">The stored path, or <c>null</c> when it is refused.</param>
    [Theory]
    [InlineData("my-door-9", "my-door-9")]
    [InlineData("  Hidden-Door ", "hidden-door")]
    [InlineData("admin", null)]
    [InlineData("Manager", null)]
    [InlineData("dashboard", null)]
    [InlineData("wp-admin", null)]
    [InlineData("short", null)]
    [InlineData("-leading", null)]
    [InlineData("has space", null)]
    [InlineData("slash/inside", null)]
    [InlineData("dots.inside", null)]
    [InlineData("our-own-ban", null)]
    [InlineData(null, null)]
    public void Validate_Path_AcceptsOnlyUncommonNames(string? path, string? expected)
    {
        // Act
        var result = AdminPath.Validate(path, ["our-own-ban"]);

        // Assert
        (result.IsSuccess ? result.Value : null).Should().Be(expected);
    }

    /// <summary>Verifies SEC-08.4: setup refuses a common name and stays open, then takes the chosen one.</summary>
    [Fact]
    public async Task Post_SetupWithCommonName_IsRefusedAndTheChosenNameWorksAfterwards()
    {
        // Arrange
        await using var running = await StartAsync();
        using var adminPort = AdminPortClient(running);
        using var wizard = await adminPort.GetAsync("/admin/", Ct);

        // Act
        using var refused = await running.Client.PostAsJsonAsync("/api/v1/setup/admin", Request("admin"), StratosJson.Options, Ct);
        using var stillOpen = await adminPort.GetAsync("/admin/", Ct);
        using var created = await running.Client.PostAsJsonAsync("/api/v1/setup/admin", Request("my-door-9"), StratosJson.Options, Ct);
        var response = await created.Content.ReadFromJsonAsync<SetupAdminResponse>(StratosJson.Options, Ct);
        using var oldDoor = await adminPort.GetAsync("/admin/", Ct);
        using var oldDoorMedia = await running.Client.GetAsync("/admin/", Ct);
        using var newDoor = await adminPort.GetAsync("/my-door-9/", Ct);
        using var newDoorMedia = await running.Client.GetAsync("/my-door-9/", Ct);

        // Assert
        wizard.StatusCode.Should().Be(HttpStatusCode.OK);
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        stillOpen.StatusCode.Should().Be(HttpStatusCode.OK);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        response!.AdminPath.Should().Be("my-door-9");
        oldDoor.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await oldDoor.Content.ReadAsStringAsync(Ct)).Should().Be("Not Found", oldDoor.ToString());
        oldDoorMedia.StatusCode.Should().Be(HttpStatusCode.NotFound);
        newDoor.StatusCode.Should().Be(HttpStatusCode.OK);
        newDoorMedia.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies the review's B3: a setup that names no path (a Server Manager that does not ask yet) stores nothing, so /admin keeps serving.</summary>
    [Fact]
    public async Task Post_SetupWithoutPath_KeepsAdminServing()
    {
        // Arrange
        await using var running = await StartAsync();
        using var adminPort = AdminPortClient(running);

        // Act
        using var created = await running.Client.PostAsJsonAsync("/api/v1/setup/admin", Request(null), StratosJson.Options, Ct);
        var response = await created.Content.ReadFromJsonAsync<SetupAdminResponse>(StratosJson.Options, Ct);
        using var door = await adminPort.GetAsync("/admin/", Ct);

        // Assert
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        response!.AdminPath.Should().BeNull();
        door.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Verifies the review's B1: a path that is the first segment of a mapped route is refused, and the request text does not show the chosen path (H3).</summary>
    [Fact]
    public async Task Put_AdminPathOfAMappedRoute_IsRefused()
    {
        // Arrange
        using var host = TestHost.Create($"--Stratos:AdminAppDir={_appDir}", "--Stratos:Admin:WebAppEnabled=true");
        _hosts.Add(host);
        await using var running = await host.StartAsync(app => app.MapGet("/videos/{id}", (string id) => id), Ct);
        await running.SignInAsAdminAsync(Ct);

        // Act
        using var refused = await running.Client.PutAsJsonAsync("/api/v1/system/admin-path", new SetAdminPathRequest("Videos"), StratosJson.Options, Ct);
        var text = Request("my-secret-door").ToString();

        // Assert
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        text.Should().NotContain("my-secret-door");
    }

    /// <summary>Verifies SEC-08.4: a server admin changes the path later under the same rules; the old one is gone at once.</summary>
    [Fact]
    public async Task Put_AdminPath_MovesTheDoorAndRefusesCommonNames()
    {
        // Arrange
        await using var running = await StartAsync();
        await running.SignInAsAdminAsync(Ct);
        using var adminPort = AdminPortClient(running);
        var before = await running.App.Services.GetRequiredService<AdminPath>().GetAsync(Ct) ?? "admin";

        // Act
        using var refused = await running.Client.PutAsJsonAsync("/api/v1/system/admin-path", new SetAdminPathRequest("Manager"), StratosJson.Options, Ct);
        using var moved = await running.Client.PutAsJsonAsync("/api/v1/system/admin-path", new SetAdminPathRequest("Second-Door-2"), StratosJson.Options, Ct);
        var current = await running.Client.GetFromJsonAsync<AdminPathDto>("/api/v1/system/admin-path", StratosJson.Options, Ct);
        using var oldDoor = await adminPort.GetAsync($"/{before}/", Ct);
        using var newDoor = await adminPort.GetAsync("/second-door-2/", Ct);

        // Assert
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        moved.StatusCode.Should().Be(HttpStatusCode.OK);
        current!.Path.Should().Be("second-door-2");
        newDoor.StatusCode.Should().Be(HttpStatusCode.OK);
        oldDoor.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies that a server set up before the choice existed has no stored path, so the host keeps serving /admin.</summary>
    [Fact]
    public async Task GetAsync_NoStoredSetting_IsNull()
    {
        // Arrange
        var store = Substitute.For<Stratos.Core.Server.IServerSettingStore>();
        var path = new AdminPath(store, TimeProvider.System, Substitute.For<IServiceProvider>());

        // Act
        var result = await path.GetAsync(Ct);

        // Assert
        result.Should().BeNull();
    }

    private static SetupAdminRequest Request(string? path) =>
        new(AdminSignIn.Email, AdminSignIn.Password, "Admin", "UTC", TimeFormat.TwentyFourHour, DateFormat.DayMonthYear, "en", "en", AdminPath: path);

    private static HttpClient AdminPortClient(RunningHost running) =>
        new() { BaseAddress = new Uri($"http://127.0.0.1:{running.App.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value.HttpPort}") };

    private async Task<RunningHost> StartAsync()
    {
        var host = TestHost.Create($"--Stratos:AdminAppDir={_appDir}", "--Stratos:Admin:WebAppEnabled=true");
        _hosts.Add(host);
        var running = await host.StartAsync(cancellationToken: Ct);
        await StratosHost.MigrateAsync(running.App, Ct);
        return running;
    }
}
