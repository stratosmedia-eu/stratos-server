// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Accounts;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Auth;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Ids;

namespace Stratos.Core.Tests.Accounts.Commands;

/// <summary>Tests setting, checking, and unlocking a profile PIN (DECISIONS.md D-16), on an in-memory repository.</summary>
public sealed class PinCommandTests
{
    private const string Pin = "4821";
    private const string Password = "Zelena-Jabuka-2026!";
    private static readonly DateTimeOffset _start = new(2026, 10, 12, 20, 0, 0, TimeSpan.Zero);

    private readonly InMemoryAccountRepository _accounts = new();
    private readonly FixedTimeProvider _time = new(_start);
    private readonly IPinHasher _pins = Substitute.For<IPinHasher>();
    private readonly IPasswordHasher _passwords = Substitute.For<IPasswordHasher>();
    private readonly ISignInStore _signIns = Substitute.For<ISignInStore>();
    private readonly PinAttempts _attempts;
    private readonly UuidV7Generator _ids;

    /// <summary>Creates hashers whose hash of a secret is a prefix plus the secret.</summary>
    public PinCommandTests()
    {
        _ids = new(_time);
        _attempts = new(_time);
        _signIns.DetachProfileAsync(Arg.Any<Guid>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([]);
        _pins.Hash(Arg.Any<string>(), Arg.Any<string?>())
            .Returns(call => new PinHashResult(call.ArgAt<string?>(1) ?? "key-" + Guid.CreateVersion7(), "pin:" + call.ArgAt<string>(0)));
        _pins.Verify(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(call => call.ArgAt<string>(1) == "pin:" + call.ArgAt<string>(0) && call.ArgAt<string>(2).StartsWith("key-", StringComparison.Ordinal));
        _passwords.Verify(Arg.Any<string>(), Arg.Any<string?>())
            .Returns(call => call.ArgAt<string?>(1) == "hash:" + call.ArgAt<string>(0) ? PasswordCheck.Success : PasswordCheck.Failed);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private SetProfilePinHandler Set => new(_accounts, _pins, _attempts, new ProfileSignIns(_signIns, new RevokedSignIns(_time), _time, Substitute.For<IStartProfileTokenStore>()), _time);

    private SetFirstProfilePinHandler First => new(_accounts, _pins, _attempts, new ProfileSignIns(_signIns, new RevokedSignIns(_time), _time, Substitute.For<IStartProfileTokenStore>()), _time);

    private VerifyProfilePinHandler Check => new(_accounts, _pins, _attempts);

    private UnlockProfilePinHandler Unlock => new(_accounts, _passwords, _attempts);

    /// <summary>Verifies that a PIN is stored only as its hash, can be changed, and can be removed again.</summary>
    [Fact]
    public async Task SetPin_NewChangedAndRemoved_StoresTheHashOrNothing()
    {
        // Arrange: no kids profile, so PINs are optional (PROF-12)
        var (account, kid) = await SeedAsync(kidsProfile: false);

        // Act
        var set = await Set.HandleAsync(account.Id, kid.Id, Pin, Cancel);
        var afterSet = await PinHashAsync(account, kid);
        var changed = await Set.HandleAsync(account.Id, kid.Id, "13572468", Cancel);
        var afterChange = await PinHashAsync(account, kid);
        var removed = await Set.HandleAsync(account.Id, kid.Id, null, Cancel);

        // Assert
        set.IsSuccess.Should().BeTrue();
        afterSet.Should().Be("pin:" + Pin);
        changed.IsSuccess.Should().BeTrue();
        afterChange.Should().Be("pin:13572468");
        removed.IsSuccess.Should().BeTrue();
        (await PinHashAsync(account, kid)).Should().BeNull();
        await _signIns.Received(2).DetachProfileAsync(kid.Id, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Verifies that the profile's PIN key is made with its first PIN and then kept: a changed PIN, a removed PIN and a
    /// PIN set again all use the same key, and two profiles never share one (DECISIONS.md D-16).
    /// </summary>
    [Fact]
    public async Task SetPin_FirstChangedRemovedAgain_KeepsTheProfilesOwnKey()
    {
        // Arrange: no kids profile, so PINs are optional (PROF-12)
        var (account, kid) = await SeedAsync(kidsProfile: false);
        var admin = account.Profiles.Single(each => each.IsAccountAdmin);

        // Act
        await Set.HandleAsync(account.Id, kid.Id, Pin, Cancel);
        var first = await PinKeyAsync(account, kid);
        await Set.HandleAsync(account.Id, kid.Id, "13572468", Cancel);
        var afterChange = await PinKeyAsync(account, kid);
        await Set.HandleAsync(account.Id, kid.Id, null, Cancel);
        var afterRemoval = await PinKeyAsync(account, kid);
        await Set.HandleAsync(account.Id, kid.Id, "9753", Cancel);
        var afterSetAgain = await PinKeyAsync(account, kid);
        await Set.HandleAsync(account.Id, admin.Id, "2468", Cancel);

        // Assert
        first.Should().NotBeNull();
        afterChange.Should().Be(first);
        afterRemoval.Should().Be(first);
        afterSetAgain.Should().Be(first);
        (await PinKeyAsync(account, admin)).Should().NotBe(first);
        (await Check.HandleAsync(account.Id, kid.Id, "9753", Cancel)).IsSuccess.Should().BeTrue();
    }

    /// <summary>Verifies that only 4 to 8 digits are a PIN, and that a profile of another account is "not found".</summary>
    /// <param name="pin">Too short, too long, letters, digits of another script, and an empty text.</param>
    [Theory]
    [InlineData("123")]
    [InlineData("123456789")]
    [InlineData("12a4")]
    [InlineData("١٢٣٤")]
    [InlineData("")]
    public async Task SetPin_NotAPinOrForeignProfile_IsRefused(string pin)
    {
        // Arrange
        var (account, kid) = await SeedAsync();
        var (other, _) = await SeedAsync("other@example.test");

        // Act
        var invalid = await Set.HandleAsync(account.Id, kid.Id, pin, Cancel);
        var foreign = await Set.HandleAsync(other.Id, kid.Id, Pin, Cancel);

        // Assert
        invalid.Error.Should().Be(PinErrors.Invalid);
        foreign.Error.Should().Be(ProfileErrors.NotFound(kid.Id));
        (await PinHashAsync(account, kid)).Should().BeNull();
    }

    /// <summary>Verifies the plain answers of a check: no PIN set, the right PIN, a wrong PIN, no PIN given, a foreign profile.</summary>
    [Fact]
    public async Task VerifyPin_RightWrongMissingAndForeign_AnswersEach()
    {
        // Arrange
        var (account, kid) = await SeedAsync();
        var (other, _) = await SeedAsync("other@example.test");
        var withoutPin = await Check.HandleAsync(account.Id, kid.Id, null, Cancel);
        await Set.HandleAsync(account.Id, kid.Id, Pin, Cancel);

        // Act
        var right = await Check.HandleAsync(account.Id, kid.Id, Pin, Cancel);
        var wrong = await Check.HandleAsync(account.Id, kid.Id, "0000", Cancel);
        var none = await Check.HandleAsync(account.Id, kid.Id, null, Cancel);
        var foreign = await Check.HandleAsync(other.Id, kid.Id, Pin, Cancel);

        // Assert
        withoutPin.IsSuccess.Should().BeTrue();
        right.IsSuccess.Should().BeTrue();
        wrong.Error.Should().Be(PinErrors.Incorrect);
        none.Error.Should().Be(PinErrors.Incorrect);
        foreign.Error.Should().Be(ProfileErrors.NotFound(kid.Id));
    }

    /// <summary>
    /// Verifies the lock of D-16: the fifth wrong PIN in a row locks; while locked even the right PIN is refused and
    /// not looked at; after 15 minutes the right PIN works again.
    /// </summary>
    [Fact]
    public async Task VerifyPin_FiveWrongInARow_LocksForFifteenMinutes()
    {
        // Arrange
        var (account, kid) = await SeedAsync();
        await Set.HandleAsync(account.Id, kid.Id, Pin, Cancel);

        // Act
        var wrong = new List<string>();
        for (var attempt = 0; attempt < PinPolicy.MaxFailures; attempt++)
        {
            wrong.Add((await Check.HandleAsync(account.Id, kid.Id, "0000", Cancel)).Error.Code);
        }

        _pins.ClearReceivedCalls();
        var rightWhileLocked = await Check.HandleAsync(account.Id, kid.Id, Pin, Cancel);
        _time.UtcNow = _start + PinPolicy.LockDuration;
        var rightAfterwards = await Check.HandleAsync(account.Id, kid.Id, Pin, Cancel);

        // Assert
        wrong.Should().Equal("pin.incorrect", "pin.incorrect", "pin.incorrect", "pin.incorrect", "pin.locked");
        rightWhileLocked.Error.Should().Be(PinErrors.Locked);
        _pins.Received(1).Verify(Pin, Arg.Any<string>(), Arg.Any<string>());
        rightAfterwards.IsSuccess.Should().BeTrue();
    }

    /// <summary>Verifies that the right PIN clears the count, so four wrong PINs now and four later never lock.</summary>
    [Fact]
    public async Task VerifyPin_RightPinBetweenWrongOnes_StartsTheCountAgain()
    {
        // Arrange
        var (account, kid) = await SeedAsync();
        await Set.HandleAsync(account.Id, kid.Id, Pin, Cancel);

        // Act
        for (var attempt = 0; attempt < PinPolicy.MaxFailures - 1; attempt++)
        {
            await Check.HandleAsync(account.Id, kid.Id, "0000", Cancel);
        }

        var right = await Check.HandleAsync(account.Id, kid.Id, Pin, Cancel);
        var results = new List<string>();
        for (var attempt = 0; attempt < PinPolicy.MaxFailures - 1; attempt++)
        {
            results.Add((await Check.HandleAsync(account.Id, kid.Id, "0000", Cancel)).Error.Code);
        }

        // Assert
        right.IsSuccess.Should().BeTrue();
        results.Should().AllBe("pin.incorrect");
    }

    /// <summary>Verifies that text that cannot be a PIN is never handed to the hasher, however long it is, and still counts as a wrong try.</summary>
    [Fact]
    public async Task VerifyPin_TextThatIsNoPin_IsNotHashedAndCounts()
    {
        // Arrange
        var (account, kid) = await SeedAsync();
        await Set.HandleAsync(account.Id, kid.Id, Pin, Cancel);

        // Act
        var result = await Check.HandleAsync(account.Id, kid.Id, new string('9', 100_000), Cancel);

        // Assert
        result.Error.Should().Be(PinErrors.Incorrect);
        _pins.DidNotReceiveWithAnyArgs().Verify(null!, null!, null!);
    }

    /// <summary>
    /// Verifies that the account's password ends a lock at once and keeps the PIN, and that a wrong password, a
    /// missing one, or a profile of another account unlocks nothing.
    /// </summary>
    [Fact]
    public async Task UnlockPin_AccountPassword_EndsTheLockAndKeepsThePin()
    {
        // Arrange
        var (account, kid) = await SeedAsync();
        var (other, _) = await SeedAsync("other@example.test");
        await Set.HandleAsync(account.Id, kid.Id, Pin, Cancel);
        for (var attempt = 0; attempt < PinPolicy.MaxFailures; attempt++)
        {
            await Check.HandleAsync(account.Id, kid.Id, "0000", Cancel);
        }

        // Act
        var wrongPassword = await Unlock.HandleAsync(account.Id, kid.Id, "Kriva-Lozinka-2026!", Cancel);
        var noPassword = await Unlock.HandleAsync(account.Id, kid.Id, null, Cancel);
        var foreign = await Unlock.HandleAsync(other.Id, kid.Id, Password, Cancel);
        var stillLocked = await Check.HandleAsync(account.Id, kid.Id, Pin, Cancel);
        var unlocked = await Unlock.HandleAsync(account.Id, kid.Id, Password, Cancel);
        var afterUnlock = await Check.HandleAsync(account.Id, kid.Id, Pin, Cancel);

        // Assert
        wrongPassword.Error.Should().Be(AuthErrors.InvalidCredentials);
        noPassword.Error.Should().Be(AuthErrors.InvalidCredentials);
        foreign.Error.Should().Be(ProfileErrors.NotFound(kid.Id));
        stillLocked.Error.Should().Be(PinErrors.Locked);
        unlocked.IsSuccess.Should().BeTrue();
        afterUnlock.IsSuccess.Should().BeTrue();
    }

    /// <summary>Verifies that a new PIN set by the account admin also ends a lock.</summary>
    [Fact]
    public async Task SetPin_WhileLocked_EndsTheLock()
    {
        // Arrange
        var (account, kid) = await SeedAsync();
        await Set.HandleAsync(account.Id, kid.Id, Pin, Cancel);
        for (var attempt = 0; attempt < PinPolicy.MaxFailures; attempt++)
        {
            await Check.HandleAsync(account.Id, kid.Id, "0000", Cancel);
        }

        // Act
        await Set.HandleAsync(account.Id, kid.Id, "9753", Cancel);
        var result = await Check.HandleAsync(account.Id, kid.Id, "9753", Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    /// <summary>Verifies that a PIN cannot be removed while the account has a kids profile, and can be again when it has none (PROF-12).</summary>
    [Fact]
    public async Task SetPin_RemoveWithKidsProfile_RefusedAndKeepsThePin()
    {
        // Arrange
        var (account, kid) = await SeedAsync();
        await Set.HandleAsync(account.Id, kid.Id, Pin, Cancel);

        // Act
        var removed = await Set.HandleAsync(account.Id, kid.Id, null, Cancel);

        // Assert
        removed.IsFailure.Should().BeTrue();
        removed.Error.Code.Should().Be("pin.removalNotAllowed");
        (await PinHashAsync(account, kid)).Should().Be("pin:" + Pin);
    }

    /// <summary>Verifies that the first-PIN step sets a PIN on an unprotected profile of an account with a kids profile.</summary>
    [Fact]
    public async Task SetFirstPin_UnprotectedProfileWithKidsProfile_SetsThePin()
    {
        // Arrange
        var (account, _) = await SeedAsync();
        var admin = account.Profiles.Single(each => each.IsAccountAdmin);

        // Act
        var result = await First.HandleAsync(account.Id, admin.Id, Pin, null, false, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        (await PinHashAsync(account, admin)).Should().Be("pin:" + Pin);
    }

    /// <summary>
    /// Verifies that the first-PIN step never changes a PIN that exists, is refused in an account without a kids profile,
    /// refuses a missing or invalid PIN, and does not find another account's profile.
    /// </summary>
    [Fact]
    public async Task SetFirstPin_ExistingPinNoKidsProfileInvalidOrForeign_Refused()
    {
        // Arrange
        var (withKids, kid) = await SeedAsync();
        await Set.HandleAsync(withKids.Id, kid.Id, Pin, Cancel);
        var (withoutKids, plain) = await SeedAsync("bo@example.test", kidsProfile: false);
        var admin = withKids.Profiles.Single(each => each.IsAccountAdmin);

        // Act
        var existing = await First.HandleAsync(withKids.Id, kid.Id, "9753", null, false, Cancel);
        var noKids = await First.HandleAsync(withoutKids.Id, plain.Id, Pin, null, false, Cancel);
        var missing = await First.HandleAsync(withKids.Id, admin.Id, null, null, false, Cancel);
        var invalid = await First.HandleAsync(withKids.Id, admin.Id, "12", null, false, Cancel);
        var foreign = await First.HandleAsync(withoutKids.Id, admin.Id, Pin, null, false, Cancel);

        // Assert
        existing.Error.Code.Should().Be("pin.alreadySet");
        (await PinHashAsync(withKids, kid)).Should().Be("pin:" + Pin);
        noKids.Error.Code.Should().Be("pin.alreadySet");
        missing.Error.Code.Should().Be("pin.invalid");
        invalid.Error.Code.Should().Be("pin.invalid");
        foreign.IsFailure.Should().BeTrue();
        foreign.Error.Code.Should().NotBe("pin.invalid");
        (await PinHashAsync(withKids, admin)).Should().BeNull();
    }

    /// <summary>
    /// Verifies who may set a first PIN: the profile itself, a token without a profile yet, and an account admin for
    /// another profile; a kids profile may not set the PIN of the adult's profile.
    /// </summary>
    [Fact]
    public async Task SetFirstPin_CallerHoldsAnotherProfile_OnlyAnAccountAdminMay()
    {
        // Arrange
        var (account, kid) = await SeedAsync();
        var admin = account.Profiles.Single(each => each.IsAccountAdmin);

        // Act
        var byKid = await First.HandleAsync(account.Id, admin.Id, Pin, kid.Id, false, Cancel);
        var byAdminForKid = await First.HandleAsync(account.Id, kid.Id, Pin, admin.Id, true, Cancel);
        var bySelf = await First.HandleAsync(account.Id, admin.Id, Pin, admin.Id, true, Cancel);

        // Assert
        byKid.Error.Should().Be(PinErrors.FirstNotAllowed);
        byAdminForKid.IsSuccess.Should().BeTrue();
        bySelf.IsSuccess.Should().BeTrue();
        (await PinHashAsync(account, admin)).Should().Be("pin:" + Pin);
    }

    private async Task<(Account Account, Profile Kid)> SeedAsync(string email = "ana@example.test", bool kidsProfile = true)
    {
        var admin = Profile.Create(_ids.NewId(), _ids.NewId(), "Ana", _start, isAccountAdmin: true).Value;
        var kid = Profile.Create(_ids.NewId(), _ids.NewId(), "Mia", _start, isKid: kidsProfile).Value;
        var account = Account.Create(_ids.NewId(), email, "hash:" + Password, false, 2, null, [admin, kid], _start).Value;
        (await _accounts.AddAsync(account, Cancel)).IsSuccess.Should().BeTrue();
        return (account, kid);
    }

    private async Task<string?> PinKeyAsync(Account account, Profile profile) =>
        (await _accounts.GetByIdAsync(account.Id, Cancel))!.Profiles.Single(each => each.Id == profile.Id).PinKey;

    private async Task<string?> PinHashAsync(Account account, Profile profile) =>
        (await _accounts.GetByIdAsync(account.Id, Cancel))!.Profiles.Single(each => each.Id == profile.Id).PinHash;
}
