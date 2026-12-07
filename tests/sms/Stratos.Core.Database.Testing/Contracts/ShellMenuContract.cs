// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Libraries.Queries;
using Stratos.Core.Preferences;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>The behaviour the shell menu (CLI-UI-10) must have on every provider: three scopes, the narrower wins, a reset returns to the next scope, hidden libraries drop out.</summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class ShellMenuContract(TestDatabase database) : RepositoryContract(database)
{
    private async Task<ShellMenuService> ServiceAsync() =>
        new(await GetAsync<IPreferenceResolver>(), await GetAsync<IPreferenceWriter>(), await GetAsync<ILibraryQueries>());

    /// <summary>Verifies that nothing stored gives the factory default.</summary>
    [Fact]
    public async Task GetAsync_NothingStored_ReturnsFactory()
    {
        var account = await SeedAccountAsync();
        var service = await ServiceAsync();
        await service.ResetAsync(PreferenceScope.Server, account.Id, null, Cancel); // the server scope is shared by the tests of this class

        var menu = await service.GetAsync(account.Id, account.Profiles[0].Id, Cancel);

        menu.Menu.Should().BeEquivalentTo(ShellMenu.Factory);
        menu.Source.Should().BeNull();
    }

    /// <summary>Verifies that profile beats account beats server, and that each reset returns to the next scope.</summary>
    [Fact]
    public async Task SetAsyncAndResetAsync_ThreeScopes_NarrowestWinsAndResetFallsBack()
    {
        var account = await SeedAccountAsync();
        var profileId = account.Profiles[0].Id;
        var service = await ServiceAsync();
        var library = await SeedLibraryAsync();
        var server = new ShellMenu(["search", "downloads"], ["home", "libraries", "settings"]);
        var accountMenu = new ShellMenu(["search"], ["home", "settings", $"library:{library.Id}"]);
        var profileMenu = new ShellMenu([$"library:{library.Id}", "search"], ["home", "settings"]);

        (await service.SetAsync(PreferenceScope.Server, account.Id, null, server, Cancel)).IsSuccess.Should().BeTrue();
        var atServer = await service.GetAsync(account.Id, profileId, Cancel);
        atServer.Menu.Should().BeEquivalentTo(server);
        atServer.Source.Should().Be(PreferenceScope.Server);

        (await service.SetAsync(PreferenceScope.Account, account.Id, profileId, accountMenu, Cancel)).IsSuccess.Should().BeTrue();
        (await service.GetAsync(account.Id, profileId, Cancel)).Menu.Should().BeEquivalentTo(accountMenu);

        (await service.SetAsync(PreferenceScope.Profile, account.Id, profileId, profileMenu, Cancel)).IsSuccess.Should().BeTrue();
        var resolved = await service.GetAsync(account.Id, profileId, Cancel);
        resolved.Menu.Should().BeEquivalentTo(profileMenu);
        resolved.Source.Should().Be(PreferenceScope.Profile);

        await service.ResetAsync(PreferenceScope.Profile, account.Id, profileId, Cancel);
        (await service.GetAsync(account.Id, profileId, Cancel)).Source.Should().Be(PreferenceScope.Account);
        await service.ResetAsync(PreferenceScope.Account, account.Id, null, Cancel);
        (await service.GetAsync(account.Id, profileId, Cancel)).Source.Should().Be(PreferenceScope.Server);
        await service.ResetAsync(PreferenceScope.Server, account.Id, null, Cancel);
        (await service.GetAsync(account.Id, profileId, Cancel)).Menu.Should().BeEquivalentTo(ShellMenu.Factory);
    }

    /// <summary>Verifies that a second write at the server scope replaces the first, and that another account does not see a profile's own menu.</summary>
    [Fact]
    public async Task SetAsync_TwiceAtServerAndProfileOfOtherAccount_ReplacesAndIsolates()
    {
        var account = await SeedAccountAsync();
        var other = await SeedAccountAsync();
        var service = await ServiceAsync();
        var first = new ShellMenu(["search"], ["home", "settings"]);
        var second = new ShellMenu(["search", "libraries"], ["home", "settings"]);

        await service.SetAsync(PreferenceScope.Server, account.Id, null, first, Cancel);
        await service.SetAsync(PreferenceScope.Server, account.Id, null, second, Cancel);
        await service.SetAsync(PreferenceScope.Profile, account.Id, account.Profiles[0].Id, first, Cancel);

        (await service.GetAsync(other.Id, other.Profiles[0].Id, Cancel)).Menu.Should().BeEquivalentTo(second);
        await service.ResetAsync(PreferenceScope.Server, account.Id, null, Cancel);
        (await service.SetAsync(PreferenceScope.Profile, account.Id, other.Profiles[0].Id, first, Cancel)).IsFailure.Should().BeTrue();
    }

    /// <summary>
    /// Verifies that the account scope takes only libraries the account may see (L1 of the 2026-10-31 audit): a library of another
    /// household is refused as at the profile scope, a granted library is accepted, and the server scope still takes any library.
    /// </summary>
    [Fact]
    public async Task SetAsync_AccountScope_TakesOnlyTheAccountsLibraries()
    {
        var restricted = await SeedAccountAsync(hasAllLibraries: false);
        var granted = await SeedLibraryAsync();
        var foreign = await SeedLibraryAsync();
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(restricted.Id, [granted.Id], Cancel);
        var service = await ServiceAsync();
        var profileId = restricted.Profiles[0].Id;

        var refused = await service.SetAsync(PreferenceScope.Account, restricted.Id, profileId, new ShellMenu([$"library:{foreign.Id}"], ["home", "settings"]), Cancel);
        var withoutProfile = await service.SetAsync(PreferenceScope.Account, restricted.Id, null, new ShellMenu([$"library:{granted.Id}"], ["home", "settings"]), Cancel);
        var accepted = await service.SetAsync(PreferenceScope.Account, restricted.Id, profileId, new ShellMenu([$"library:{granted.Id}"], ["home", "settings"]), Cancel);
        var server = await service.SetAsync(PreferenceScope.Server, restricted.Id, null, new ShellMenu([$"library:{foreign.Id}"], ["home", "settings"]), Cancel);

        refused.IsFailure.Should().BeTrue();
        refused.Error.Code.Should().Be("shellMenu.libraryNotAvailable");
        withoutProfile.IsFailure.Should().BeTrue("without a profile the visible libraries are not known, so none may be pinned");
        accepted.IsSuccess.Should().BeTrue();
        server.IsSuccess.Should().BeTrue();
        await service.ResetAsync(PreferenceScope.Server, restricted.Id, null, Cancel);
    }

    /// <summary>Verifies that a pinned library the profile may not see is refused on write and a library that is deleted drops out when resolved.</summary>
    [Fact]
    public async Task SetAsync_LibraryProfileCannotSee_IsRefusedAndMissingLibraryDropsOut()
    {
        var restricted = await SeedAccountAsync(hasAllLibraries: false);
        var library = await SeedLibraryAsync();
        var service = await ServiceAsync();
        var menu = new ShellMenu([$"library:{library.Id}"], ["home", "settings"]);

        (await service.SetAsync(PreferenceScope.Profile, restricted.Id, restricted.Profiles[0].Id, menu, Cancel)).IsFailure.Should().BeTrue();

        (await service.SetAsync(PreferenceScope.Server, restricted.Id, null, menu, Cancel)).IsSuccess.Should().BeTrue();
        (await service.GetAsync(restricted.Id, restricted.Profiles[0].Id, Cancel)).Menu.Top.Should().BeEmpty();

        var all = await SeedAccountAsync();
        (await service.GetAsync(all.Id, all.Profiles[0].Id, Cancel)).Menu.Top.Should().ContainSingle();
        await service.ResetAsync(PreferenceScope.Server, all.Id, null, Cancel);
    }

    /// <summary>Verifies the shape rules: unknown id, duplicate across lists, Home or Settings missing.</summary>
    /// <param name="top">The top list.</param>
    /// <param name="rail">The rail list.</param>
    [Theory]
    [InlineData("bogus", "home,settings")]
    [InlineData("search,home", "home,settings")]
    [InlineData("search", "home")]
    [InlineData("search", "settings")]
    [InlineData("library:not-a-guid", "home,settings")]
    public async Task SetAsync_InvalidShape_IsRefused(string top, string rail)
    {
        var account = await SeedAccountAsync();
        var menu = new ShellMenu(top.Split(','), rail.Split(','));

        var stored = await (await ServiceAsync()).SetAsync(PreferenceScope.Profile, account.Id, account.Profiles[0].Id, menu, Cancel);

        stored.IsFailure.Should().BeTrue();
    }
}
