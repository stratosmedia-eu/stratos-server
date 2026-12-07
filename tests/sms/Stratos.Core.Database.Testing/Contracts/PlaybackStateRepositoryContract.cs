// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Playback;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IPlaybackStateRepository"/> must have on every database provider (DB-05).
/// Each provider's test project derives one class from it.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class PlaybackStateRepositoryContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _played = new(2026, 10, 11, 20, 30, 0, TimeSpan.Zero);

    /// <summary>Verifies that a profile with no state for an item gets none.</summary>
    [Fact]
    public async Task GetAsync_NoState_ReturnsNull()
    {
        // Arrange
        var repository = await GetAsync<IPlaybackStateRepository>();

        // Act
        var state = await repository.GetAsync(Guid.CreateVersion7(), Guid.CreateVersion7(), Cancel);

        // Assert
        state.Should().BeNull();
    }

    /// <summary>Verifies that a saved state comes back as it was saved, including a missing last-played time.</summary>
    /// <param name="withLastPlayed">Whether the state carries a last-played time.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveAsync_NewState_ComesBackFromGet(bool withLastPlayed)
    {
        // Arrange
        var repository = await GetAsync<IPlaybackStateRepository>();
        var (account, item) = await SeedAsync();
        var state = PlaybackState.Create(account.Profiles[0].Id, item, 754_000, isPlayed: true, withLastPlayed ? _played : null).Value;

        // Act
        await repository.SaveAsync(state, Cancel);
        var stored = await repository.GetAsync(state.ProfileId, state.MediaItemId, Cancel);

        // Assert
        stored.Should().BeEquivalentTo(state);
    }

    /// <summary>Verifies that saving again replaces the profile's earlier state for the same item and touches no other.</summary>
    [Fact]
    public async Task SaveAsync_SecondSave_ReplacesTheFirstOfThatProfileOnly()
    {
        // Arrange
        var repository = await GetAsync<IPlaybackStateRepository>();
        var (account, item) = await SeedAsync(profileCount: 1);
        var (profile, other) = (account.Profiles[0].Id, account.Profiles[1].Id);
        await repository.SaveAsync(PlaybackState.Create(profile, item, 1_000).Value, Cancel);
        await repository.SaveAsync(PlaybackState.Create(other, item, 9_000).Value, Cancel);
        var later = PlaybackState.Create(profile, item, 2_000, isPlayed: true, _played).Value;

        // Act
        await repository.SaveAsync(later, Cancel);

        // Assert
        (await repository.GetAsync(profile, item, Cancel)).Should().BeEquivalentTo(later);
        (await repository.GetAsync(other, item, Cancel))!.PositionMs.Should().Be(9_000);
    }

    /// <summary>Verifies direct edits update only the supplied fields for the asking profile, including when there was no row.</summary>
    [Fact]
    public async Task UpdateAsync_OnlyReplacesSuppliedPlaybackFields()
    {
        // Arrange
        var repository = await GetAsync<IPlaybackStateRepository>();
        var (account, item) = await SeedAsync(profileCount: 1);
        var (profile, other) = (account.Profiles[0].Id, account.Profiles[1].Id);
        await repository.SaveAsync(PlaybackState.Create(other, item, 9_000).Value, Cancel);

        // Act
        await repository.UpdateAsync(profile, item, positionMs: null, isPlayed: true, _played, Cancel);
        var initialized = await repository.GetAsync(profile, item, Cancel);
        var later = _played.AddMinutes(1);
        await repository.UpdateAsync(profile, item, 12_345, isPlayed: null, later, Cancel);
        var moved = await repository.GetAsync(profile, item, Cancel);
        await repository.UpdateAsync(profile, item, positionMs: null, isPlayed: false, lastPlayedAt: null, Cancel);
        var unmarked = await repository.GetAsync(profile, item, Cancel);

        // Assert
        initialized.Should().BeEquivalentTo(PlaybackState.Create(profile, item, 0, true, _played).Value);
        moved.Should().BeEquivalentTo(PlaybackState.Create(profile, item, 12_345, true, later).Value);
        unmarked.Should().BeEquivalentTo(PlaybackState.Create(profile, item, 12_345, false, later).Value);
        (await repository.GetAsync(other, item, Cancel))!.PositionMs.Should().Be(9_000);
    }

    /// <summary>Verifies that a deleted state is gone and that deleting a missing one reports false.</summary>
    [Fact]
    public async Task DeleteAsync_ExistingAndMissingState_ReportsWhetherOneWasDeleted()
    {
        // Arrange
        var repository = await GetAsync<IPlaybackStateRepository>();
        var (account, item) = await SeedAsync();
        var profile = account.Profiles[0].Id;
        await repository.SaveAsync(PlaybackState.Create(profile, item, 1_000).Value, Cancel);

        // Act
        var first = await repository.DeleteAsync(profile, item, Cancel);
        var second = await repository.DeleteAsync(profile, item, Cancel);

        // Assert
        first.Should().BeTrue();
        second.Should().BeFalse();
        (await repository.GetAsync(profile, item, Cancel)).Should().BeNull();
    }

    private async Task<(Account Account, Guid ItemId)> SeedAsync(int profileCount = 0)
    {
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        return (await SeedAccountAsync(profileCount), item.Id);
    }
}
