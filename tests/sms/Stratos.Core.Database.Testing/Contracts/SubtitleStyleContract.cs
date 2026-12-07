// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Preferences;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>The behaviour the subtitle style (SUB-05.3) must have on every provider: stored per profile, defaults medium and shadow, another account's profile refused.</summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class SubtitleStyleContract(TestDatabase database) : RepositoryContract(database)
{
    /// <summary>Verifies that a profile without a stored choice gets the defaults.</summary>
    [Fact]
    public async Task GetAsync_NothingStored_ReturnsMediumAndShadow()
    {
        var account = await SeedAccountAsync();
        var service = new SubtitleStyleService(await GetAsync<IPreferenceResolver>(), await GetAsync<IPreferenceWriter>());

        var look = await service.GetAsync(account.Id, account.Profiles[0].Id, Cancel);

        look.Should().Be(SubtitleStyle.Default);
    }

    /// <summary>Verifies that a stored style is read back, that a second write replaces the first, and that it is the profile's own.</summary>
    [Fact]
    public async Task SetAsync_TwiceThenGet_ReturnsLastValueForThatProfileOnly()
    {
        var account = await SeedAccountAsync();
        var other = await SeedAccountAsync();
        var service = new SubtitleStyleService(await GetAsync<IPreferenceResolver>(), await GetAsync<IPreferenceWriter>());
        var profileId = account.Profiles[0].Id;

        (await service.SetAsync(account.Id, profileId, new SubtitleStyle("large", "contrast"), Cancel)).Should().BeTrue();
        (await service.SetAsync(account.Id, profileId, new SubtitleStyle("small", "inverse"), Cancel)).Should().BeTrue();

        (await service.GetAsync(account.Id, profileId, Cancel)).Should().Be(new SubtitleStyle("small", "inverse"));
        (await service.GetAsync(other.Id, other.Profiles[0].Id, Cancel)).Should().Be(SubtitleStyle.Default);
    }

    /// <summary>Verifies that another account's profile cannot be written, and that an unknown value is refused.</summary>
    [Fact]
    public async Task SetAsync_ForeignProfileOrBadValue_ReturnsFalse()
    {
        var account = await SeedAccountAsync();
        var other = await SeedAccountAsync();
        var service = new SubtitleStyleService(await GetAsync<IPreferenceResolver>(), await GetAsync<IPreferenceWriter>());

        (await service.SetAsync(account.Id, other.Profiles[0].Id, new SubtitleStyle("large", "box"), Cancel)).Should().BeFalse();
        (await service.SetAsync(account.Id, account.Profiles[0].Id, new SubtitleStyle("huge", "box"), Cancel)).Should().BeFalse();
        (await service.GetAsync(other.Id, other.Profiles[0].Id, Cancel)).Should().Be(SubtitleStyle.Default);
    }
}
