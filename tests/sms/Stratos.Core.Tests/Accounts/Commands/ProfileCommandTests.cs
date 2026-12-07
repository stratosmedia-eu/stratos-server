// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Accounts;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Auth;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Sdk;

namespace Stratos.Core.Tests.Accounts.Commands;

/// <summary>Tests the profile use cases of an account admin, on an in-memory repository, and the role rule.</summary>
public sealed class ProfileCommandTests
{
    private sealed class InMemoryServerSettings : Stratos.Core.Server.IServerSettingStore
    {
        private readonly Dictionary<string, Stratos.Core.Server.ServerSetting> _values = [];

        public Task<Stratos.Core.Server.ServerSetting?> GetAsync(string key, CancellationToken cancellationToken = default) =>
            Task.FromResult(_values.GetValueOrDefault(key));

        public Task SetAsync(Stratos.Core.Server.ServerSetting setting, DateTimeOffset changedAt, CancellationToken cancellationToken = default)
        {
            _values[setting.Key] = setting;
            return Task.CompletedTask;
        }
    }

    private static readonly DateTimeOffset _start = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    private readonly InMemoryAccountRepository _accounts = new();
    private readonly FixedTimeProvider _time = new(_start);
    private readonly ISignInStore _signIns = Substitute.For<ISignInStore>();
    private readonly IStartProfileTokenStore _startTokens = Substitute.For<IStartProfileTokenStore>();
    private readonly UuidV7Generator _ids;
    private readonly ProfileSignIns _profileSignIns;
    private readonly InMemoryServerSettings _settings = new();
    private readonly ProfileLimitSetting _limit;

    /// <summary>Creates the identifier generator and the sign-in detach on the test clock.</summary>
    public ProfileCommandTests()
    {
        _ids = new(_time);
        _limit = new(_settings);
        _profileSignIns = new(_signIns, new RevokedSignIns(_time), _time, _startTokens);
        _signIns.DetachProfileAsync(Arg.Any<Guid>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([]);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that a new profile is added to the account as asked, without a PIN, and that the account's change time moves.</summary>
    [Fact]
    public async Task CreateProfile_ValidDetails_AddsTheProfile()
    {
        // Arrange
        var account = await SeedAsync(adminPin: true);
        _time.UtcNow = _start.AddMinutes(10);

        // Act
        var result = await new CreateProfileHandler(_accounts, _ids, _profileSignIns, _limit, _time).HandleAsync(account.Id, new(" Mia ", IsKid: true, Language: "en-GB"), Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var stored = await _accounts.GetByIdAsync(account.Id, Cancel);
        stored!.UpdatedAt.Should().Be(_start.AddMinutes(10));
        stored.Profiles.Should().HaveCount(2);
        var profile = stored.Profiles.Single(each => each.Id == result.Value);
        profile.Name.Should().Be("Mia");
        profile.IsKid.Should().BeTrue();
        profile.IsAccountAdmin.Should().BeFalse();
        profile.Language.Should().Be("en-GB");
        profile.PinHash.Should().BeNull();
        profile.HouseholdProfileId.Should().NotBe(profile.Id);
    }

    /// <summary>Verifies the rules of a new profile: a free name (ignoring case), a kid is no admin, a language tag, a known account.</summary>
    [Fact]
    public async Task CreateProfile_RuleBroken_ReturnsTheErrorAndWritesNothing()
    {
        // Arrange
        var account = await SeedAsync();
        var handler = new CreateProfileHandler(_accounts, _ids, _profileSignIns, _limit, _time);
        var unknown = Guid.CreateVersion7();
        var writes = _accounts.Writes;

        // Act
        var sameName = await handler.HandleAsync(account.Id, new("ANA"), Cancel);
        var kidAdmin = await handler.HandleAsync(account.Id, new("Mia", IsKid: true, IsAccountAdmin: true), Cancel);
        var language = await handler.HandleAsync(account.Id, new("Mia", Language: "english"), Cancel);
        var noName = await handler.HandleAsync(account.Id, new("  "), Cancel);
        var missing = await handler.HandleAsync(unknown, new("Mia"), Cancel);

        // Assert
        sameName.Error.Should().Be(ProfileErrors.NameTaken);
        kidAdmin.Error.Should().Be(ProfileErrors.KidCannotBeAdmin);
        language.Error.Should().Be(ProfileErrors.LanguageInvalid);
        noName.Error.Should().Be(ProfileErrors.NameInvalid);
        missing.Error.Should().Be(AccountErrors.NotFound(unknown));
        _accounts.Writes.Should().Be(writes);
    }

    /// <summary>Verifies that an account stops taking profiles at its limit.</summary>
    [Fact]
    public async Task CreateProfile_AccountIsFull_ReturnsProfileLimitReached()
    {
        // Arrange
        var account = await SeedAsync();
        var handler = new CreateProfileHandler(_accounts, _ids, _profileSignIns, _limit, _time);
        for (var number = account.Profiles.Count; number < Account.DefaultMaxProfiles; number++)
        {
            (await handler.HandleAsync(account.Id, new($"Profil {number}"), Cancel)).IsSuccess.Should().BeTrue();
        }

        // Act
        var result = await handler.HandleAsync(account.Id, new("Jedan previše"), Cancel);

        // Assert
        result.Error.Should().Be(AccountErrors.ProfileLimitReached);
        (await _accounts.GetByIdAsync(account.Id, Cancel))!.Profiles.Should().HaveCount(Account.DefaultMaxProfiles);
    }

    /// <summary>Verifies that a server admin can lower the limit, and that the handler then enforces the stored value.</summary>
    [Fact]
    public async Task CreateProfile_LimitSetByAdmin_StopsAtThatLimit()
    {
        // Arrange
        var account = await SeedAsync();
        (await _limit.SetAsync(2, _start, Cancel)).IsSuccess.Should().BeTrue();
        var handler = new CreateProfileHandler(_accounts, _ids, _profileSignIns, _limit, _time);

        // Act
        var second = await handler.HandleAsync(account.Id, new("Zweites"), Cancel);
        var third = await handler.HandleAsync(account.Id, new("Drittes"), Cancel);

        // Assert
        second.IsSuccess.Should().BeTrue();
        third.Error.Should().Be(AccountErrors.ProfileLimitReached);
    }

    /// <summary>Verifies that limits outside 1 to 100 are refused and a stored junk value falls back to the default.</summary>
    /// <param name="value">The limit.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(101)]
    public async Task ProfileLimit_OutOfRange_IsRefusedAndNotStored(int value)
    {
        // Act
        var result = await _limit.SetAsync(value, _start, Cancel);

        // Assert
        result.Error.Should().Be(AccountErrors.ProfileLimitInvalid);
        (await _limit.GetAsync(Cancel)).Should().Be(Account.DefaultMaxProfiles);
        await _settings.SetAsync(new(ProfileLimitSetting.Key, "\"many\""), _start, Cancel);
        (await _limit.GetAsync(Cancel)).Should().Be(Account.DefaultMaxProfiles);
    }

    /// <summary>Verifies that an update replaces name, kind, and language and keeps the profile's identifiers, PIN, and rating group.</summary>
    [Fact]
    public async Task UpdateProfile_NewDetails_ReplacesThemAndKeepsPinAndIdentifiers()
    {
        // Arrange
        var group = Guid.CreateVersion7();
        var kid = Profile.Create(_ids.NewId(), _ids.NewId(), "Mia", _start, pinHash: "pin-hash", pinKey: "pin-key", isKid: true, ratingGroupId: group).Value;
        var account = await SeedAsync(kid);
        _time.UtcNow = _start.AddDays(1);

        // Act
        var result = await new UpdateProfileHandler(_accounts, _profileSignIns, _time).HandleAsync(account.Id, kid.Id, new("Mia Marija", IsKid: false, IsAccountAdmin: true, "hr"), Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var stored = (await _accounts.GetByIdAsync(account.Id, Cancel))!.Profiles.Single(each => each.Id == kid.Id);
        stored.Name.Should().Be("Mia Marija");
        stored.IsKid.Should().BeFalse();
        stored.IsAccountAdmin.Should().BeTrue();
        stored.Language.Should().Be("hr");
        stored.PinHash.Should().Be("pin-hash");
        stored.PinKey.Should().Be("pin-key");
        stored.RatingGroupId.Should().Be(group);
        stored.HouseholdProfileId.Should().Be(kid.HouseholdProfileId);
        stored.CreatedAt.Should().Be(_start);
        stored.UpdatedAt.Should().Be(_start.AddDays(1));
        await _signIns.DidNotReceive().DetachProfileAsync(Arg.Any<Guid>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Verifies that taking the account-admin right from a profile detaches the sign-ins on it (SEC-R4, M1), so the access
    /// tokens that carry the right stop working at once, and ends its start tokens (GAPS #126).
    /// </summary>
    [Fact]
    public async Task UpdateProfile_AccountAdminDemoted_DetachesItsSignIns()
    {
        // Arrange
        var second = Profile.Create(_ids.NewId(), _ids.NewId(), "Ivo", _start, isAccountAdmin: true).Value;
        var account = await SeedAsync(second);

        // Act
        var result = await new UpdateProfileHandler(_accounts, _profileSignIns, _time).HandleAsync(account.Id, second.Id, new("Ivo", IsKid: false, IsAccountAdmin: false), Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _signIns.Received(1).DetachProfileAsync(second.Id, _start, Arg.Any<CancellationToken>());
        await _startTokens.Received(1).DeleteForProfileAsync(second.Id, Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Verifies that giving an account its first kids profile detaches the sign-ins of the profiles without a PIN (PROF-12),
    /// not those of a profile with one, and that a second kids profile does not detach them again.
    /// </summary>
    [Fact]
    public async Task CreateProfile_FirstKidsProfile_DetachesTheSignInsOfProfilesWithoutPin()
    {
        // Arrange
        var account = await SeedAsync(adminPin: true);
        var admin = account.Profiles.Single();
        var handler = new CreateProfileHandler(_accounts, _ids, _profileSignIns, _limit, _time);

        // Act
        var plain = await handler.HandleAsync(account.Id, new("Ivo", IsKid: false, IsAccountAdmin: false), Cancel);
        var kid = await handler.HandleAsync(account.Id, new("Mia", IsKid: true, IsAccountAdmin: false), Cancel);
        var secondKid = await handler.HandleAsync(account.Id, new("Noa", IsKid: true, IsAccountAdmin: false), Cancel);

        // Assert
        plain.IsSuccess.Should().BeTrue();
        kid.IsSuccess.Should().BeTrue();
        secondKid.IsSuccess.Should().BeTrue();
        await _signIns.DidNotReceive().DetachProfileAsync(admin.Id, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        await _signIns.Received(1).DetachProfileAsync(plain.Value, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        await _signIns.Received(1).DetachProfileAsync(kid.Value, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        await _signIns.DidNotReceive().DetachProfileAsync(secondKid.Value, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Verifies the review rule of PROF-12: while an account-admin profile has no PIN, the account gets no kids profile and no
    /// new account-admin profile (anyone could set that admin's first PIN); once the admin has a PIN, both are allowed.
    /// </summary>
    [Fact]
    public async Task CreateProfile_AdminProfileWithoutPin_RefusesTheFirstKidsProfile()
    {
        // Arrange
        var pinless = await SeedAsync();
        var protectedAccount = await SeedAsync(email: "bo@example.test", adminPin: true);
        var handler = new CreateProfileHandler(_accounts, _ids, _profileSignIns, _limit, _time);
        var writes = _accounts.Writes;

        // Act
        var refused = await handler.HandleAsync(pinless.Id, new("Mia", IsKid: true), Cancel);
        var allowed = await handler.HandleAsync(protectedAccount.Id, new("Mia", IsKid: true), Cancel);
        var newAdmin = await handler.HandleAsync(protectedAccount.Id, new("Ivo", IsAccountAdmin: true), Cancel);

        // Assert
        refused.Error.Should().Be(PinErrors.AdminPinRequired);
        _accounts.Writes.Should().Be(writes + 1);
        allowed.IsSuccess.Should().BeTrue();
        newAdmin.Error.Should().Be(PinErrors.AdminPinRequired);
    }

    /// <summary>
    /// Verifies that making a profile the first kids profile detaches the sign-ins of the profiles without a PIN, but not those of a
    /// profile that has one (PROF-12), and that it is refused while an account-admin profile has no PIN.
    /// </summary>
    [Fact]
    public async Task UpdateProfile_BecomesFirstKidsProfile_DetachesOnlyProfilesWithoutPin()
    {
        // Arrange
        var protectedProfile = Profile.Create(_ids.NewId(), _ids.NewId(), "Ivo", _start, pinHash: "pin-hash", pinKey: "pin-key").Value;
        var plain = Profile.Create(_ids.NewId(), _ids.NewId(), "Noa", _start).Value;
        var account = await SeedAsync(protectedProfile, adminPin: true);
        var withPlain = await SeedAsync(plain, email: "bo@example.test");
        var handler = new UpdateProfileHandler(_accounts, _profileSignIns, _time);

        // Act
        var refused = await handler.HandleAsync(withPlain.Id, plain.Id, new("Noa", IsKid: true, IsAccountAdmin: false), Cancel);
        var result = await handler.HandleAsync(account.Id, protectedProfile.Id, new("Ivo", IsKid: true, IsAccountAdmin: false), Cancel);

        // Assert
        refused.Error.Should().Be(PinErrors.AdminPinRequired);
        result.IsSuccess.Should().BeTrue();
        await _signIns.DidNotReceive().DetachProfileAsync(Arg.Any<Guid>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Verifies what an update refuses: taking the admin right from the account's only admin, another profile's name,
    /// and a profile of another account, which is answered as "not found" so that its existence is not told.
    /// </summary>
    [Fact]
    public async Task UpdateProfile_RuleBrokenOrForeignProfile_ReturnsTheErrorAndWritesNothing()
    {
        // Arrange
        var kid = Profile.Create(_ids.NewId(), _ids.NewId(), "Mia", _start, isKid: true).Value;
        var account = await SeedAsync(kid);
        var other = await SeedAsync(email: "other@example.test");
        var admin = account.Profiles.Single(each => each.IsAccountAdmin);
        var handler = new UpdateProfileHandler(_accounts, _profileSignIns, _time);
        var writes = _accounts.Writes;

        // Act
        var lastAdmin = await handler.HandleAsync(account.Id, admin.Id, new("Ana", IsKid: false, IsAccountAdmin: false), Cancel);
        var nameTaken = await handler.HandleAsync(account.Id, kid.Id, new("ana", IsKid: true, IsAccountAdmin: false), Cancel);
        var foreign = await handler.HandleAsync(other.Id, kid.Id, new("Mia", IsKid: true, IsAccountAdmin: false), Cancel);

        // Assert
        lastAdmin.Error.Should().Be(AccountErrors.AdminProfileRequired);
        nameTaken.Error.Should().Be(ProfileErrors.NameTaken);
        foreign.Error.Should().Be(ProfileErrors.NotFound(kid.Id));
        _accounts.Writes.Should().Be(writes);
    }

    /// <summary>Verifies that a profile can be removed, but not the account's last admin and not a profile of another account.</summary>
    [Fact]
    public async Task DeleteProfile_OrdinaryLastAdminAndForeign_RemovesOnlyTheOrdinaryOne()
    {
        // Arrange
        var kid = Profile.Create(_ids.NewId(), _ids.NewId(), "Mia", _start, isKid: true).Value;
        var account = await SeedAsync(kid);
        var other = await SeedAsync(email: "other@example.test");
        var admin = account.Profiles.Single(each => each.IsAccountAdmin);
        var events = Substitute.For<IEventPublisher>();
        var handler = new DeleteProfileHandler(_accounts, _profileSignIns, _time, events);

        // Act
        var foreign = await handler.HandleAsync(other.Id, kid.Id, Cancel);
        var lastAdmin = await handler.HandleAsync(account.Id, admin.Id, Cancel);
        var ordinary = await handler.HandleAsync(account.Id, kid.Id, Cancel);
        var again = await handler.HandleAsync(account.Id, kid.Id, Cancel);

        // Assert
        foreign.Error.Should().Be(ProfileErrors.NotFound(kid.Id));
        lastAdmin.Error.Should().Be(AccountErrors.AdminProfileRequired);
        ordinary.IsSuccess.Should().BeTrue();
        again.Error.Should().Be(ProfileErrors.NotFound(kid.Id));
        (await _accounts.GetByIdAsync(account.Id, Cancel))!.Profiles.Should().ContainSingle().Which.Id.Should().Be(admin.Id);
        await events.Received(1).PublishAsync(Arg.Is<AccountAccessChanged>(e => e.AccountId == account.Id), Arg.Any<CancellationToken>());
        await _signIns.Received(2).DetachProfileAsync(Arg.Any<Guid>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        await _signIns.Received(2).DetachProfileAsync(kid.Id, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies the role rule: only an account admin manages anything, and the server only in a server-admin account.</summary>
    /// <param name="accountIsServerAdmin">Whether the account manages the server.</param>
    /// <param name="profileIsAccountAdmin">Whether the profile may manage its account.</param>
    /// <param name="expected">The role.</param>
    [Theory]
    [InlineData(true, true, UserRole.ServerAdmin)]
    [InlineData(false, true, UserRole.AccountAdmin)]
    [InlineData(true, false, UserRole.Viewer)]
    [InlineData(false, false, UserRole.Viewer)]
    public void ProfileRoles_AccountAndProfile_GiveTheRole(bool accountIsServerAdmin, bool profileIsAccountAdmin, UserRole expected) =>
        ProfileRoles.For(accountIsServerAdmin, profileIsAccountAdmin).Should().Be(expected);

    private async Task<Account> SeedAsync(Profile? second = null, string email = "ana@example.test", bool adminPin = false)
    {
        var admin = Profile.Create(_ids.NewId(), _ids.NewId(), "Ana", _start, isAccountAdmin: true, pinHash: adminPin ? "admin-hash" : null, pinKey: adminPin ? "admin-key" : null).Value;
        Profile[] profiles = second is null ? [admin] : [admin, second];
        var account = Account.Create(_ids.NewId(), email, "hash", false, 2, null, profiles, _start).Value;
        (await _accounts.AddAsync(account, Cancel)).IsSuccess.Should().BeTrue();
        return account;
    }
}
