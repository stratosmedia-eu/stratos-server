// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Auth.SignIns;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// What every provider's <see cref="IStartProfileTokenStore"/> must do (GAPS #126): one start token per sign-in, found only
/// while the sign-in is active, and gone with its sign-in, its profile, or the account.
/// </summary>
/// <param name="database">The database of the test class.</param>
public abstract class StartProfileTokenStoreContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _now = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that a stored token is found with its profile, hash and time, and that a second one replaces the first.</summary>
    [Fact]
    public async Task SetAsync_TwiceOnOneSignIn_KeepsOnlyTheSecond()
    {
        // Arrange
        var tokens = await GetAsync<IStartProfileTokenStore>();
        var account = await SeedAccountAsync(extraProfiles: 1);
        var signIn = await SeedSignInAsync(account);
        var first = Token(signIn, account.Profiles[0].Id);
        var second = Token(signIn, account.Profiles[1].Id) with { CreatedAt = _now.AddMinutes(5) };

        // Act
        var storedFirst = await tokens.SetAsync(first, Cancel);
        var storedSecond = await tokens.SetAsync(second, Cancel);
        var found = await tokens.FindAsync(signIn.Id, Cancel);

        // Assert
        storedFirst.Should().BeTrue();
        storedSecond.Should().BeTrue();
        found.Should().NotBeNull();
        found!.ProfileId.Should().Be(account.Profiles[1].Id);
        found.TokenHash.Should().Equal(second.TokenHash);
        found.ProfileStamp.Should().Equal(second.ProfileStamp);
        found.CreatedAt.Should().Be(_now.AddMinutes(5));
    }

    /// <summary>Verifies that an ended sign-in gets no token, and that the token of a sign-in that ends is no longer found.</summary>
    [Fact]
    public async Task SetAndFind_EndedSignIn_NothingIsStoredOrFound()
    {
        // Arrange
        var tokens = await GetAsync<IStartProfileTokenStore>();
        var signIns = await GetAsync<ISignInStore>();
        var account = await SeedAccountAsync();
        var ended = await SeedSignInAsync(account);
        var later = await SeedSignInAsync(account);
        await signIns.RevokeAsync(ended.Id, _now, Cancel);
        (await tokens.SetAsync(Token(later, account.Profiles[0].Id), Cancel)).Should().BeTrue();

        // Act
        var storedOnEnded = await tokens.SetAsync(Token(ended, account.Profiles[0].Id), Cancel);
        await signIns.RevokeAsync(later.Id, _now.AddMinutes(1), Cancel);

        // Assert
        storedOnEnded.Should().BeFalse();
        (await tokens.FindAsync(ended.Id, Cancel)).Should().BeNull();
        (await tokens.FindAsync(later.Id, Cancel)).Should().BeNull();
        (await tokens.SetAsync(Token(Guid.CreateVersion7(), account.Profiles[0].Id), Cancel)).Should().BeFalse("an unknown sign-in gets no token");
    }

    /// <summary>Verifies that removing a sign-in's token leaves the others, and removing a profile's tokens takes them from every sign-in but leaves other profiles'.</summary>
    [Fact]
    public async Task DeleteAsync_AndDeleteForProfileAsync_RemoveOnlyWhatTheyName()
    {
        // Arrange
        var tokens = await GetAsync<IStartProfileTokenStore>();
        var account = await SeedAccountAsync(extraProfiles: 1);
        var (kept, onProfile, other, alone) = (await SeedSignInAsync(account), await SeedSignInAsync(account), await SeedSignInAsync(account), await SeedSignInAsync(account));
        var profile = account.Profiles[0].Id;
        await tokens.SetAsync(Token(kept, account.Profiles[1].Id), Cancel);
        await tokens.SetAsync(Token(onProfile, profile), Cancel);
        await tokens.SetAsync(Token(other, profile), Cancel);
        await tokens.SetAsync(Token(alone, account.Profiles[1].Id), Cancel);

        // Act
        await tokens.DeleteForProfileAsync(profile, Cancel);
        await tokens.DeleteAsync(alone.Id, Cancel);
        await tokens.DeleteAsync(Guid.CreateVersion7(), Cancel);

        // Assert
        (await tokens.FindAsync(kept.Id, Cancel)).Should().NotBeNull();
        (await tokens.FindAsync(onProfile.Id, Cancel)).Should().BeNull();
        (await tokens.FindAsync(other.Id, Cancel)).Should().BeNull();
        (await tokens.FindAsync(alone.Id, Cancel)).Should().BeNull();
    }

    /// <summary>Verifies that deleting the account removes its sign-ins' tokens with them (cascade).</summary>
    [Fact]
    public async Task DeleteAccount_WithStartToken_RemovesIt()
    {
        // Arrange
        var tokens = await GetAsync<IStartProfileTokenStore>();
        var account = await SeedAccountAsync();
        var signIn = await SeedSignInAsync(account);
        await tokens.SetAsync(Token(signIn, account.Profiles[0].Id), Cancel);

        // Act
        await (await GetAsync<IAccountRepository>()).DeleteAsync(account.Id, Cancel);

        // Assert
        await using var connection = await OpenConnectionAsync();
        (await Dapper.SqlMapper.ExecuteScalarAsync<long>(connection, "SELECT COUNT(*) FROM profile_start_tokens WHERE sign_in_id = @Id", new { signIn.Id })).Should().Be(0);
    }

    private static StartProfileToken Token(SignIn signIn, Guid profileId) => Token(signIn.Id, profileId);

    private static StartProfileToken Token(Guid signInId, Guid profileId) =>
        new(signInId, profileId, RefreshTokenSecret.New().Hash, RefreshTokenSecret.New().Hash, _now);

    private async Task<SignIn> SeedSignInAsync(Account account)
    {
        var store = await GetAsync<ISignInStore>();
        var device = Guid.CreateVersion7();
        await store.UpsertDeviceAsync(Device.Create(account.Id, device, "Living room TV", "Stratos Media Player", "1.0", _now).Value, Cancel);
        var signIn = new SignIn(Guid.CreateVersion7(), account.Id, device, null, SignInKind.Native, _now, _now + SignInLifetimes.NativeMaximum, _now);
        var hash = RefreshTokenSecret.New().Hash;
        await store.AddAsync(signIn, new RefreshToken(Guid.CreateVersion7(), signIn.Id, account.Id, hash, _now, _now + SignInLifetimes.RefreshToken), Cancel);
        return signIn;
    }
}
