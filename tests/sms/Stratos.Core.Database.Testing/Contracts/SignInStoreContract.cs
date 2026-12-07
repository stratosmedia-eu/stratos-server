// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Auth.SignIns;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>What every provider's <see cref="ISignInStore"/> must do: devices, sign-ins, and the guarded refresh-token rotation.</summary>
/// <param name="database">The database of the test class.</param>
public abstract class SignInStoreContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _now = new(2026, 10, 16, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that a device is stored once per account and install, and that signing in again updates its texts and last-seen time but not when it was first seen.</summary>
    [Fact]
    public async Task UpsertDeviceAsync_SameInstallAgain_UpdatesItInPlace()
    {
        // Arrange
        var store = await GetAsync<ISignInStore>();
        var account = await SeedAccountAsync();
        var deviceId = Guid.CreateVersion7();
        var first = Device.Create(account.Id, deviceId, "Living room TV", "Stratos Media Player", "1.0", _now).Value;
        var second = Device.Create(account.Id, deviceId, "Living room TV (new)", "Stratos Media Player", "1.1", _now.AddDays(3)).Value;

        // Act
        await store.UpsertDeviceAsync(first, Cancel);
        await store.UpsertDeviceAsync(second, Cancel);
        var signIn = await SeedSignInAsync(store, account, deviceId);

        // Assert
        await using var connection = await OpenConnectionAsync();
        var row = await Dapper.SqlMapper.QuerySingleAsync<(string Name, string ClientVersion, DateTimeOffset CreatedAt, DateTimeOffset LastSeenAt)>(
            connection,
            "SELECT name, client_version, created_at, last_seen_at FROM devices WHERE account_id = @AccountId AND device_id = @DeviceId",
            new { AccountId = account.Id, DeviceId = deviceId });
        row.Name.Should().Be("Living room TV (new)");
        row.ClientVersion.Should().Be("1.1");
        row.CreatedAt.Should().Be(_now);
        row.LastSeenAt.Should().Be(_now.AddDays(3));
        signIn.Should().NotBeNull();
    }

    /// <summary>Verifies that a stored sign-in and its first token are found by the token's hash, and that an unknown hash finds nothing.</summary>
    [Fact]
    public async Task FindAsync_StoredToken_ReturnsItWithItsSignIn()
    {
        // Arrange
        var store = await GetAsync<ISignInStore>();
        var account = await SeedAccountAsync();
        var (signIn, token, secret) = await SeedSignInAsync(store, account);

        // Act
        var found = await store.FindAsync(RefreshTokenSecret.Hash(secret), Cancel);
        var unknown = await store.FindAsync(RefreshTokenSecret.Hash("not-a-token"), Cancel);

        // Assert
        found.Should().NotBeNull();
        found!.Value.Token.Should().BeEquivalentTo(token);
        found.Value.SignIn.Should().Be(signIn);
        unknown.Should().BeNull();
        (await store.GetAsync(signIn.Id, Cancel)).Should().Be(signIn);
    }

    /// <summary>Verifies that a token is rotated once: the successor is stored, the token points at it, and a second rotation of the same token is refused.</summary>
    [Fact]
    public async Task RotateAsync_SameTokenTwice_RotatesOnlyOnce()
    {
        // Arrange
        var store = await GetAsync<ISignInStore>();
        var account = await SeedAccountAsync();
        var (signIn, token, _) = await SeedSignInAsync(store, account);
        var (first, firstSecret) = Successor(signIn, _now.AddMinutes(20));
        var (second, _) = Successor(signIn, _now.AddMinutes(20));

        // Act
        var once = await store.RotateAsync(token.Id, first, Cancel);
        var twice = await store.RotateAsync(token.Id, second, Cancel);

        // Assert
        once.Should().BeTrue();
        twice.Should().BeFalse();
        var old = await store.FindAsync(token.TokenHash, Cancel);
        old!.Value.Token.RotatedAt.Should().Be(_now.AddMinutes(20));
        old.Value.Token.ReplacedById.Should().Be(first.Id);
        old.Value.SignIn.LastUsedAt.Should().Be(_now.AddMinutes(20));
        (await store.FindAsync(RefreshTokenSecret.Hash(firstSecret), Cancel)).Should().NotBeNull();
        (await store.FindAsync(second.TokenHash, Cancel)).Should().BeNull();
    }

    /// <summary>Verifies the guard of the rotation: of eight requests with the same token at the same moment exactly one rotates it.</summary>
    [Fact]
    public async Task RotateAsync_SeveralAtOnce_ExactlyOneWins()
    {
        // Arrange
        var store = await GetAsync<ISignInStore>();
        var account = await SeedAccountAsync();
        var (signIn, token, _) = await SeedSignInAsync(store, account);
        var successors = Enumerable.Range(0, 8).Select(_ => Successor(signIn, _now.AddMinutes(1)).Token).ToArray();

        // Act
        var results = await Task.WhenAll(successors.Select(successor => Task.Run(() => store.RotateAsync(token.Id, successor, Cancel), Cancel)));

        // Assert
        results.Count(rotated => rotated).Should().Be(1);
    }

    /// <summary>
    /// Verifies the grace re-issue: the new successor is stored and the token points at it, and the successor given out
    /// before stays valid (the client may have received it).
    /// </summary>
    [Fact]
    public async Task ReissueAsync_RotatedToken_AddsASuccessorAndKeepsTheEarlierOne()
    {
        // Arrange
        var store = await GetAsync<ISignInStore>();
        var account = await SeedAccountAsync();
        var (signIn, token, _) = await SeedSignInAsync(store, account);
        var (earlier, _) = Successor(signIn, _now.AddMinutes(1));
        await store.RotateAsync(token.Id, earlier, Cancel);
        var (fresh, freshSecret) = Successor(signIn, _now.AddMinutes(1).AddSeconds(10));

        // Act
        var reissued = await store.ReissueAsync(token.Id, fresh, Cancel);

        // Assert
        reissued.Should().BeTrue();
        (await store.FindAsync(earlier.TokenHash, Cancel))!.Value.Token.RevokedAt.Should().BeNull();
        (await store.FindAsync(RefreshTokenSecret.Hash(freshSecret), Cancel))!.Value.Token.RevokedAt.Should().BeNull();
        (await store.FindAsync(token.TokenHash, Cancel))!.Value.Token.ReplacedById.Should().Be(fresh.Id);
    }

    /// <summary>Verifies that ending a sign-in revokes it and every token once, that it reports whether it was still active, and that a revoked token can be neither rotated nor re-issued.</summary>
    [Fact]
    public async Task RevokeAsync_ActiveSignIn_EndsItAndAllItsTokens()
    {
        // Arrange
        var store = await GetAsync<ISignInStore>();
        var account = await SeedAccountAsync();
        var (signIn, token, _) = await SeedSignInAsync(store, account);
        var (successor, _) = Successor(signIn, _now.AddMinutes(1));
        await store.RotateAsync(token.Id, successor, Cancel);

        // Act
        var first = await store.RevokeAsync(signIn.Id, _now.AddMinutes(2), Cancel);
        var again = await store.RevokeAsync(signIn.Id, _now.AddMinutes(3), Cancel);
        var unknown = await store.RevokeAsync(Guid.CreateVersion7(), _now, Cancel);

        // Assert
        first.Should().BeTrue();
        again.Should().BeFalse();
        unknown.Should().BeFalse();
        (await store.GetAsync(signIn.Id, Cancel))!.RevokedAt.Should().Be(_now.AddMinutes(2));
        (await store.FindAsync(token.TokenHash, Cancel))!.Value.Token.RevokedAt.Should().Be(_now.AddMinutes(2));
        (await store.FindAsync(successor.TokenHash, Cancel))!.Value.Token.RevokedAt.Should().Be(_now.AddMinutes(2));
        (await store.RotateAsync(successor.Id, Successor(signIn, _now.AddMinutes(4)).Token, Cancel)).Should().BeFalse();
        (await store.ReissueAsync(token.Id, Successor(signIn, _now.AddMinutes(4)).Token, Cancel)).Should().BeFalse();
    }

    /// <summary>Verifies that the chosen profile is recorded on an active sign-in, and refused on an ended one.</summary>
    [Fact]
    public async Task SetProfileAsync_ActiveAndEndedSignIn_RecordsOnlyOnTheActiveOne()
    {
        // Arrange
        var store = await GetAsync<ISignInStore>();
        var account = await SeedAccountAsync(extraProfiles: 1);
        var (signIn, _, _) = await SeedSignInAsync(store, account);
        var other = account.Profiles[1].Id;

        // Act
        var active = await store.SetProfileAsync(signIn.Id, other, Cancel);
        var stored = await store.GetAsync(signIn.Id, Cancel);
        await store.RevokeAsync(signIn.Id, _now.AddMinutes(1), Cancel);
        var ended = await store.SetProfileAsync(signIn.Id, account.Profiles[0].Id, Cancel);

        // Assert
        active.Should().BeTrue();
        stored!.ProfileId.Should().Be(other);
        ended.Should().BeFalse();
        (await store.GetAsync(signIn.Id, Cancel))!.ProfileId.Should().Be(other);
    }

    /// <summary>
    /// Verifies that taking a profile away from its sign-ins (SEC-R4, M1) clears the choice of an active native one, ends
    /// an active compatible one with its token, leaves sign-ins on other profiles and ended ones alone, and reports the
    /// sign-ins it changed.
    /// </summary>
    [Fact]
    public async Task DetachProfileAsync_SignInsOnTheProfile_DetachesNativeAndEndsCompat()
    {
        // Arrange
        var store = await GetAsync<ISignInStore>();
        var account = await SeedAccountAsync(extraProfiles: 1);
        var teen = account.Profiles[1].Id;
        var (native, nativeToken, _) = await SeedSignInAsync(store, account, profileId: teen);
        var (compat, compatToken, _) = await SeedSignInAsync(store, account, profileId: teen, kind: SignInKind.Compat);
        var (ended, _, _) = await SeedSignInAsync(store, account, profileId: teen);
        var (onOther, _, _) = await SeedSignInAsync(store, account);
        await store.RevokeAsync(ended.Id, _now.AddMinutes(1), Cancel);

        // Act
        var detached = await store.DetachProfileAsync(teen, _now.AddMinutes(5), Cancel);
        var again = await store.DetachProfileAsync(teen, _now.AddMinutes(6), Cancel);

        // Assert
        detached.Should().BeEquivalentTo([native.Id, compat.Id]);
        again.Should().BeEmpty();
        var nativeAfter = (await store.GetAsync(native.Id, Cancel))!;
        nativeAfter.ProfileId.Should().BeNull();
        nativeAfter.RevokedAt.Should().BeNull();
        (await store.FindAsync(nativeToken.TokenHash, Cancel))!.Value.Token.RevokedAt.Should().BeNull();
        (await store.GetAsync(compat.Id, Cancel))!.RevokedAt.Should().Be(_now.AddMinutes(5));
        (await store.FindAsync(compatToken.TokenHash, Cancel))!.Value.Token.RevokedAt.Should().Be(_now.AddMinutes(5));
        (await store.GetAsync(ended.Id, Cancel))!.ProfileId.Should().Be(teen);
        (await store.GetAsync(onOther.Id, Cancel))!.ProfileId.Should().Be(account.Profiles[0].Id);
    }

    /// <summary>Verifies that ending all of an account's sign-ins keeps the one asked for, leaves other accounts alone, and reports the ones it ended.</summary>
    [Fact]
    public async Task RevokeAllAsync_ExceptOne_EndsTheOthersOfThatAccountOnly()
    {
        // Arrange
        var store = await GetAsync<ISignInStore>();
        var account = await SeedAccountAsync();
        var other = await SeedAccountAsync();
        var (keep, keepToken, _) = await SeedSignInAsync(store, account);
        var (end, endToken, _) = await SeedSignInAsync(store, account);
        var (foreign, _, _) = await SeedSignInAsync(store, other);

        // Act
        var ended = await store.RevokeAllAsync(account.Id, keep.Id, _now.AddMinutes(5), Cancel);
        var again = await store.RevokeAllAsync(account.Id, keep.Id, _now.AddMinutes(6), Cancel);

        // Assert
        ended.Should().Equal(end.Id);
        again.Should().BeEmpty();
        (await store.GetAsync(keep.Id, Cancel))!.RevokedAt.Should().BeNull();
        (await store.FindAsync(keepToken.TokenHash, Cancel))!.Value.Token.RevokedAt.Should().BeNull();
        (await store.FindAsync(endToken.TokenHash, Cancel))!.Value.Token.RevokedAt.Should().Be(_now.AddMinutes(5));
        (await store.GetAsync(foreign.Id, Cancel))!.RevokedAt.Should().BeNull();
    }

    /// <summary>Verifies that deleting an account takes its devices, sign-ins, and tokens with it.</summary>
    [Fact]
    public async Task DeleteAccount_WithSignIns_RemovesThemAll()
    {
        // Arrange
        var store = await GetAsync<ISignInStore>();
        var account = await SeedAccountAsync();
        var (signIn, token, _) = await SeedSignInAsync(store, account);

        // Act
        await (await GetAsync<IAccountRepository>()).DeleteAsync(account.Id, Cancel);

        // Assert
        (await store.GetAsync(signIn.Id, Cancel)).Should().BeNull();
        (await store.FindAsync(token.TokenHash, Cancel)).Should().BeNull();
    }

    private static (RefreshToken Token, string Secret) Successor(SignIn signIn, DateTimeOffset at)
    {
        var (secret, hash) = RefreshTokenSecret.New();
        return (new RefreshToken(Guid.CreateVersion7(), signIn.Id, signIn.AccountId, hash, at, at + SignInLifetimes.RefreshToken), secret);
    }

    private static async Task<(SignIn SignIn, RefreshToken Token, string Secret)> SeedSignInAsync(
        ISignInStore store, Account account, Guid? deviceId = null, Guid? profileId = null, SignInKind kind = SignInKind.Native)
    {
        var device = deviceId ?? Guid.CreateVersion7();
        if (deviceId is null)
        {
            await store.UpsertDeviceAsync(Device.Create(account.Id, device, "Phone", "Stratos Media Player", "1.0", _now).Value, Cancel);
        }

        var signIn = new SignIn(Guid.CreateVersion7(), account.Id, device, profileId ?? account.Profiles[0].Id, kind, _now, _now + SignInLifetimes.NativeMaximum, _now);
        var (token, secret) = Successor(signIn, _now);
        await store.AddAsync(signIn, token, Cancel);
        return (signIn, token, secret);
    }
}
