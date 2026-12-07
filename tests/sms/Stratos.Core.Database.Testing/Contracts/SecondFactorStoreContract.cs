// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth.SecondFactors;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>The behaviour <see cref="ISecondFactorStore"/> must have on every provider (2FA-01).</summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class SecondFactorStoreContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _now = new(2026, 10, 22, 19, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that a factor reads back as stored, and that a second one for the same account is refused.</summary>
    [Fact]
    public async Task AddTotpAsync_SecondForSameAccount_IsRefusedAndFirstReadsBack()
    {
        // Arrange
        var store = await GetAsync<ISecondFactorStore>();
        var account = await SeedAccountAsync();
        var first = new TotpFactor(Guid.CreateVersion7(), account.Id, [1, 2, 3], null, _now);

        // Act
        var added = await store.AddTotpAsync(first, Cancel);
        var again = await store.AddTotpAsync(first with { Id = Guid.CreateVersion7(), ProtectedSecret = [9] }, Cancel);

        // Assert
        added.Should().BeTrue();
        again.Should().BeFalse();
        (await store.FindTotpAsync(account.Id, Cancel)).Should().BeEquivalentTo(first);
    }

    /// <summary>Verifies the replay guard in the database: a step is recorded once, an earlier step never after it.</summary>
    [Fact]
    public async Task TryUseStepAsync_SameOrEarlierStep_IsRefused()
    {
        // Arrange
        var store = await GetAsync<ISecondFactorStore>();
        var account = await SeedAccountAsync();
        var factor = new TotpFactor(Guid.CreateVersion7(), account.Id, [1], null, _now);
        await store.AddTotpAsync(factor, Cancel);

        // Act
        var first = await store.TryUseStepAsync(factor.Id, 100, _now, Cancel);
        var same = await store.TryUseStepAsync(factor.Id, 100, _now, Cancel);
        var earlier = await store.TryUseStepAsync(factor.Id, 99, _now, Cancel);
        var later = await store.TryUseStepAsync(factor.Id, 101, _now, Cancel);

        // Assert
        (first, same, earlier, later).Should().Be((true, false, false, true));
        (await store.FindTotpAsync(account.Id, Cancel))!.LastUsedStep.Should().Be(101);
    }

    /// <summary>Verifies that two requests with the same code at once record it only once.</summary>
    [Fact]
    public async Task TryUseStepAsync_TwentyParallelUsesOfOneStep_OnlyOneSucceeds()
    {
        // Arrange
        var store = await GetAsync<ISecondFactorStore>();
        var account = await SeedAccountAsync();
        var factor = new TotpFactor(Guid.CreateVersion7(), account.Id, [1], null, _now);
        await store.AddTotpAsync(factor, Cancel);

        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => store.TryUseStepAsync(factor.Id, 7, _now, Cancel)));

        // Assert
        results.Count(result => result).Should().Be(1);
    }

    /// <summary>Verifies that removing the app deletes it and an account without one finds nothing.</summary>
    [Fact]
    public async Task RemoveTotpAsync_Enrolled_IsGone()
    {
        // Arrange
        var store = await GetAsync<ISecondFactorStore>();
        var account = await SeedAccountAsync();
        await store.AddTotpAsync(new TotpFactor(Guid.CreateVersion7(), account.Id, [1], null, _now), Cancel);

        // Act
        var removed = await store.RemoveTotpAsync(account.Id, Cancel);

        // Assert
        removed.Should().BeTrue();
        (await store.FindTotpAsync(account.Id, Cancel)).Should().BeNull();
        (await store.RemoveTotpAsync(account.Id, Cancel)).Should().BeFalse();
    }
}
