// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Stratos.MediaServer.Tests.Streaming;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Accounts;

/// <summary>The shell menu (CLI-UI-10) on a started host: the factory default, the three scopes, a reset, and a refused list.</summary>
public sealed class ShellMenuEndpointTests : IDisposable
{
    private const string Mine = "/api/v1/accounts/me/shell-menu";
    private const string AccountDefault = "/api/v1/accounts/me/shell-menu/default";
    private const string ServerDefault = "/api/v1/system/shell-menu";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-shell-menu-tests-{Guid.NewGuid():N}");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies that the profile starts on the factory menu, takes the server's, then the account's, then its own, and that each reset returns to the next one.</summary>
    [Fact]
    public async Task ShellMenu_ThreeScopes_NarrowestWinsAndResetFallsBack()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var server = new ShellMenuDto(["search", "downloads"], ["home", "libraries", "settings"]);
        var account = new ShellMenuDto(["search"], ["home", "settings"]);
        var own = new ShellMenuDto(["settings", "search"], ["home"]);

        // Act and assert
        (await Read(world, Mine)).Source.Should().Be("factory");

        (await world.Client.PutAsJsonAsync(ServerDefault, server, StratosJson.Options, Cancel)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Read(world, Mine)).Should().BeEquivalentTo(server with { Source = "server" });

        (await world.Client.PutAsJsonAsync(AccountDefault, account, StratosJson.Options, Cancel)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Read(world, Mine)).Should().BeEquivalentTo(account with { Source = "account" });

        (await world.Client.PutAsJsonAsync(Mine, own, StratosJson.Options, Cancel)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Read(world, Mine)).Should().BeEquivalentTo(own with { Source = "profile" });

        (await world.Client.DeleteAsync(Mine, Cancel)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Read(world, Mine)).Source.Should().Be("account");
        (await world.Client.DeleteAsync(AccountDefault, Cancel)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Read(world, Mine)).Source.Should().Be("server");
        (await world.Client.DeleteAsync(ServerDefault, Cancel)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await Read(world, Mine)).Source.Should().Be("factory");
    }

    /// <summary>Verifies that a list with an unknown entry, a duplicate, or without Settings is a 400 that changes nothing.</summary>
    [Fact]
    public async Task ShellMenu_InvalidLists_AreRefusedAndChangeNothing()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var bad = new[]
        {
            new ShellMenuDto(["nonsense"], ["home", "settings"]),
            new ShellMenuDto(["home"], ["home", "settings"]),
            new ShellMenuDto(["search"], ["home"]),
        };

        // Act and assert
        foreach (var menu in bad)
        {
            (await world.Client.PutAsJsonAsync(Mine, menu, StratosJson.Options, Cancel)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        (await Read(world, Mine)).Source.Should().Be("factory");
    }

    private static async Task<ShellMenuDto> Read(StreamWorld world, string path) =>
        (await world.Client.GetFromJsonAsync<ShellMenuDto>(path, StratosJson.Options, Cancel))!;
}
