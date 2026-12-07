// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Preferences;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>The behaviour the shell layout (S7020) must have on every provider: stored per profile, defaults top and left, another account's profile refused.</summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class ShellLayoutContract(TestDatabase database) : RepositoryContract(database)
{
    /// <summary>Verifies that a profile without a stored choice gets the defaults.</summary>
    [Fact]
    public async Task GetAsync_NothingStored_ReturnsTopAndLeft()
    {
        var account = await SeedAccountAsync();
        var service = new ShellLayoutService(await GetAsync<IPreferenceResolver>(), await GetAsync<IPreferenceWriter>());

        var layout = await service.GetAsync(account.Id, account.Profiles[0].Id, Cancel);

        layout.Should().Be(ShellLayout.Default);
    }

    /// <summary>Verifies that a stored layout is read back, that a second write replaces the first, and that it is the profile's own.</summary>
    [Fact]
    public async Task SetAsync_TwiceThenGet_ReturnsLastValueForThatProfileOnly()
    {
        var account = await SeedAccountAsync();
        var other = await SeedAccountAsync();
        var service = new ShellLayoutService(await GetAsync<IPreferenceResolver>(), await GetAsync<IPreferenceWriter>());
        var profileId = account.Profiles[0].Id;

        (await service.SetAsync(account.Id, profileId, new ShellLayout("bottom", "right"), Cancel)).Should().BeTrue();
        (await service.SetAsync(account.Id, profileId, new ShellLayout("top", "right"), Cancel)).Should().BeTrue();

        (await service.GetAsync(account.Id, profileId, Cancel)).Should().Be(new ShellLayout("top", "right"));
        (await service.GetAsync(other.Id, other.Profiles[0].Id, Cancel)).Should().Be(ShellLayout.Default);
    }

    /// <summary>Verifies that another account's profile cannot be written, and that an unknown value is refused.</summary>
    [Fact]
    public async Task SetAsync_ForeignProfileOrBadValue_ReturnsFalse()
    {
        var account = await SeedAccountAsync();
        var other = await SeedAccountAsync();
        var service = new ShellLayoutService(await GetAsync<IPreferenceResolver>(), await GetAsync<IPreferenceWriter>());

        (await service.SetAsync(account.Id, other.Profiles[0].Id, new ShellLayout("bottom", "left"), Cancel)).Should().BeFalse();
        (await service.SetAsync(account.Id, account.Profiles[0].Id, new ShellLayout("middle", "left"), Cancel)).Should().BeFalse();
        (await service.GetAsync(other.Id, other.Profiles[0].Id, Cancel)).Should().Be(ShellLayout.Default);
    }
}
