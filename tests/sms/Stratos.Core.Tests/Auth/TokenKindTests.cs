// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Accounts;
using Stratos.Core.Auth;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Auth.SignIns.Commands;
using Stratos.Core.Ids;
using Stratos.Core.Net;
using Stratos.Core.Tests.Accounts.Commands;

namespace Stratos.Core.Tests.Auth;

/// <summary>
/// Tests the boundary between the two kinds of sign-in, which keep their tokens in one table (SEC-R4, H1): a refresh
/// takes only a native sign-in's token, and the compatible check takes only a compatible token that was never rotated.
/// </summary>
public sealed class TokenKindTests
{
    private static readonly DateTimeOffset _start = new(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);

    private readonly InMemoryAccountRepository _accounts = new();
    private readonly ISignInStore _store = Substitute.For<ISignInStore>();
    private readonly FixedTimeProvider _time = new(_start);
    private readonly RevokedSignIns _revoked;
    private readonly UuidV7Generator _ids;

    /// <summary>Creates the clock-bound helpers.</summary>
    public TokenKindTests()
    {
        _revoked = new(_time);
        _ids = new(_time);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that a compatible sign-in's token is refused by the refresh, and is not rotated or revoked by it.</summary>
    [Fact]
    public async Task Refresh_CompatToken_IsRefusedAndLeftAsItWas()
    {
        // Arrange
        var (token, stored) = await SeedAsync(SignInKind.Compat, rotatedAt: null);
        var handler = new RefreshHandler(_store, _accounts, _revoked, new RemoteSignInOptions(), _ids, _time);

        // Act
        var result = await handler.HandleAsync(token, CallerOrigin.LocalMachine, Cancel);

        // Assert
        result.Error.Should().Be(AuthErrors.InvalidToken);
        await _store.DidNotReceive().RotateAsync(Arg.Any<Guid>(), Arg.Any<RefreshToken>(), Arg.Any<CancellationToken>());
        await _store.DidNotReceive().ReissueAsync(Arg.Any<Guid>(), Arg.Any<RefreshToken>(), Arg.Any<CancellationToken>());
        await _store.DidNotReceive().RevokeAsync(Arg.Any<Guid>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        _revoked.Contains(stored.SignInId).Should().BeFalse();
    }

    /// <summary>Verifies that a native sign-in's token still refreshes.</summary>
    [Fact]
    public async Task Refresh_NativeToken_IsRotated()
    {
        // Arrange
        var (token, stored) = await SeedAsync(SignInKind.Native, rotatedAt: null);
        _store.RotateAsync(stored.Id, Arg.Any<RefreshToken>(), Arg.Any<CancellationToken>()).Returns(true);
        var handler = new RefreshHandler(_store, _accounts, _revoked, new RemoteSignInOptions(), _ids, _time);

        // Act
        var result = await handler.HandleAsync(token, CallerOrigin.LocalMachine, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.SignInId.Should().Be(stored.SignInId);
    }

    /// <summary>
    /// Verifies that a refresh does not hand a profile without a PIN back to a sign-in once the account requires PINs
    /// (PROF-12): the grant carries no profile, so the device has to choose it again and set the PIN.
    /// </summary>
    [Fact]
    public async Task Refresh_PinlessProfileInAccountWithKidsProfile_GrantsNoProfile()
    {
        // Arrange
        var (token, stored) = await SeedAsync(SignInKind.Native, rotatedAt: null, withKid: true);
        _store.RotateAsync(stored.Id, Arg.Any<RefreshToken>(), Arg.Any<CancellationToken>()).Returns(true);
        var handler = new RefreshHandler(_store, _accounts, _revoked, new RemoteSignInOptions(), _ids, _time);

        // Act
        var result = await handler.HandleAsync(token, CallerOrigin.LocalMachine, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.ProfileId.Should().BeNull();
    }

    /// <summary>Verifies that a compatible token marked rotated is refused: a compatible token is never rotated by its own API.</summary>
    [Fact]
    public async Task ValidateCompat_RotatedToken_IsRefused()
    {
        // Arrange
        var (token, _) = await SeedAsync(SignInKind.Compat, rotatedAt: _start);
        var validator = new CompatTokenValidator(_store, _accounts, _revoked, new RemoteSignInOptions(), _time);

        // Act
        var result = await validator.ValidateAsync(token, CallerOrigin.LocalMachine, Cancel);

        // Assert
        result.Error.Should().Be(AuthErrors.InvalidToken);
    }

    /// <summary>Verifies that a compatible token that was never rotated still works.</summary>
    [Fact]
    public async Task ValidateCompat_FreshToken_IsAccepted()
    {
        // Arrange
        var (token, _) = await SeedAsync(SignInKind.Compat, rotatedAt: null);
        var validator = new CompatTokenValidator(_store, _accounts, _revoked, new RemoteSignInOptions(), _time);

        // Act
        var result = await validator.ValidateAsync(token, CallerOrigin.LocalMachine, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    private async Task<(string Token, RefreshToken Stored)> SeedAsync(SignInKind kind, DateTimeOffset? rotatedAt, bool withKid = false)
    {
        var profile = Profile.Create(_ids.NewId(), _ids.NewId(), "Ana", _start, isAccountAdmin: true).Value;
        Profile[] profiles = withKid ? [profile, Profile.Create(_ids.NewId(), _ids.NewId(), "Mia", _start, isKid: true).Value] : [profile];
        var account = Account.Create(_ids.NewId(), "ana@example.test", "hash", true, 2, null, profiles, _start).Value;
        (await _accounts.AddAsync(account, Cancel)).IsSuccess.Should().BeTrue();

        var signIn = new SignIn(_ids.NewId(), account.Id, Guid.CreateVersion7(), profile.Id, kind, _start, _start.AddDays(30), _start);
        var (token, hash) = RefreshTokenSecret.New();
        var stored = new RefreshToken(_ids.NewId(), signIn.Id, account.Id, hash, _start, _start.AddDays(30), rotatedAt);
        _store.FindAsync(Arg.Is<byte[]>(each => each.SequenceEqual(hash)), Arg.Any<CancellationToken>()).Returns((stored, signIn));
        return (token, stored);
    }
}
