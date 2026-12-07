// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Accounts;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Auth;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Sdk.Auth;

namespace Stratos.Core.Tests.Accounts.Commands;

/// <summary>Tests the account use cases of a server admin and the password change, on an in-memory repository.</summary>
public sealed class AccountCommandTests
{
    private const string Password = "Zelena-Jabuka-2026!";
    private const string NewPassword = "Plava-Kruska-2027?";
    private static readonly DateTimeOffset _start = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    private readonly InMemoryAccountRepository _accounts = new();
    private readonly FixedTimeProvider _time = new(_start);
    private readonly IPasswordHasher _hasher = Substitute.For<IPasswordHasher>();
    private readonly PasswordPolicy _policy = new(["Password-12345678"]);
    private readonly ISignInStore _signIns = Substitute.For<ISignInStore>();
    private readonly UuidV7Generator _ids;

    /// <summary>Creates a hasher whose hash of a password is <c>hash:</c> plus the password.</summary>
    public AccountCommandTests()
    {
        _ids = new(_time);
        _hasher.Hash(Arg.Any<string>()).Returns(call => "hash:" + call.Arg<string>());
        _hasher.Verify(Arg.Any<string>(), Arg.Any<string?>())
            .Returns(call => call.ArgAt<string?>(1) == "hash:" + call.ArgAt<string>(0) ? PasswordCheck.Success : PasswordCheck.Failed);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies the defaults of DECISIONS.md D-16: a guest account gets the default stream limit, a household account
    /// none, a named limit wins, and no created account manages the server.
    /// </summary>
    /// <param name="isHousehold">Whether the request ticks "household".</param>
    /// <param name="requested">The limit in the request, or <c>null</c>.</param>
    /// <param name="expected">The limit the account gets.</param>
    [Theory]
    [InlineData(false, null, 5)]
    [InlineData(true, null, 0)]
    [InlineData(false, 0, 0)]
    [InlineData(true, 3, 3)]
    public async Task CreateAccount_HouseholdOrGuest_GetsItsStreamLimit(bool isHousehold, int? requested, int expected)
    {
        // Arrange
        var handler = new CreateAccountHandler(_accounts, _policy, _hasher, _ids, _time);
        var request = new CreateAccountRequest(" Marko@Example.test ", Password, "Marko", isHousehold, requested, "hr", "hr");

        // Act
        var result = await handler.HandleAsync(request, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var account = _accounts.All.Should().ContainSingle().Subject;
        account.Id.Should().Be(result.Value);
        account.Email.Should().Be("marko@example.test");
        account.PasswordHash.Should().Be("hash:" + Password);
        account.IsServerAdmin.Should().BeFalse();
        account.IsHousehold.Should().Be(isHousehold);
        account.MaxConcurrentStreams.Should().Be(expected);
        account.RatingCountry.Should().Be("HR");
        var profile = account.Profiles.Should().ContainSingle().Subject;
        profile.Name.Should().Be("Marko");
        profile.IsAccountAdmin.Should().BeTrue();
        profile.Language.Should().Be("hr");
    }

    /// <summary>Verifies that a refused value is reported with its code and nothing is stored.</summary>
    /// <param name="field">Which value is wrong.</param>
    /// <param name="value">The wrong value.</param>
    /// <param name="expectedCode">The code of the error.</param>
    [Theory]
    [InlineData("password", "Password-12345678", "password.tooCommon")]
    [InlineData("password", "kratka", "password.tooShort")]
    [InlineData("email", "marko", "account.emailInvalid")]
    [InlineData("profileName", "", "profile.nameInvalid")]
    [InlineData("language", "Hrvatski", "profile.languageInvalid")]
    [InlineData("ratingCountry", "HRV", "account.ratingCountryInvalid")]
    [InlineData("streams", "101", "account.maxConcurrentStreamsInvalid")]
    public async Task CreateAccount_ValueRefused_ReturnsItsErrorAndStoresNothing(string field, string value, string expectedCode)
    {
        // Arrange
        var handler = new CreateAccountHandler(_accounts, _policy, _hasher, _ids, _time);
        var valid = new CreateAccountRequest("marko@example.test", Password, "Marko");
        var request = field switch
        {
            "password" => valid with { Password = value },
            "email" => valid with { Email = value },
            "profileName" => valid with { ProfileName = value },
            "language" => valid with { Language = value },
            "ratingCountry" => valid with { RatingCountry = value },
            _ => valid with { MaxConcurrentStreams = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture) },
        };

        // Act
        var result = await handler.HandleAsync(request, Cancel);

        // Assert
        result.Error.Code.Should().Be(expectedCode);
        _accounts.All.Should().BeEmpty();
    }

    /// <summary>Verifies that a second account cannot take an e-mail address that is in use, whatever its casing.</summary>
    [Fact]
    public async Task CreateAccount_EmailInUse_ReturnsEmailTaken()
    {
        // Arrange
        var handler = new CreateAccountHandler(_accounts, _policy, _hasher, _ids, _time);
        await handler.HandleAsync(new("marko@example.test", Password, "Marko"), Cancel);

        // Act
        var result = await handler.HandleAsync(new("MARKO@example.test", Password, "Drugi"), Cancel);

        // Assert
        result.Error.Should().Be(AccountErrors.EmailTaken);
        _accounts.All.Should().ContainSingle();
    }

    /// <summary>Verifies that an update replaces the three values a server admin sets, stamps the change, and leaves the rest alone.</summary>
    [Fact]
    public async Task UpdateAccount_NewLimits_ReplacesThemAndKeepsEverythingElse()
    {
        // Arrange
        var account = await SeedAsync();
        _time.UtcNow = _start.AddHours(1);

        // Act
        var result = await new UpdateAccountHandler(_accounts, _time).HandleAsync(account.Id, new(IsHousehold: true, MaxConcurrentStreams: 0, RatingCountry: "de"), Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var stored = await _accounts.GetByIdAsync(account.Id, Cancel);
        stored!.IsHousehold.Should().BeTrue();
        stored.MaxConcurrentStreams.Should().Be(0);
        stored.RatingCountry.Should().Be("DE");
        stored.UpdatedAt.Should().Be(_start.AddHours(1));
        stored.Should().BeEquivalentTo(account, options => options
            .Excluding(each => each.IsHousehold).Excluding(each => each.MaxConcurrentStreams)
            .Excluding(each => each.RatingCountry).Excluding(each => each.UpdatedAt));
    }

    /// <summary>Verifies the answers of an update that cannot be made: an unknown account, a limit out of range, a country that is none.</summary>
    [Fact]
    public async Task UpdateAccount_UnknownAccountOrInvalidValue_ReturnsTheErrorAndWritesNothing()
    {
        // Arrange
        var account = await SeedAsync();
        var handler = new UpdateAccountHandler(_accounts, _time);
        var unknown = Guid.CreateVersion7();
        var writes = _accounts.Writes;

        // Act
        var missing = await handler.HandleAsync(unknown, new(false, 2), Cancel);
        var streams = await handler.HandleAsync(account.Id, new(false, -1), Cancel);
        var country = await handler.HandleAsync(account.Id, new(false, 2, "Croatia"), Cancel);

        // Assert
        missing.Error.Should().Be(AccountErrors.NotFound(unknown));
        streams.Error.Should().Be(AccountErrors.MaxConcurrentStreamsInvalid);
        country.Error.Should().Be(AccountErrors.RatingCountryInvalid);
        _accounts.Writes.Should().Be(writes);
    }

    /// <summary>
    /// Verifies that the server keeps an account that manages it: the only server admin cannot be deleted, one of
    /// two can, and an ordinary account always can.
    /// </summary>
    [Fact]
    public async Task DeleteAccount_LastServerAdmin_IsRefusedWhileOthersGo()
    {
        // Arrange
        var owner = await SeedAsync("owner@example.test", isServerAdmin: true);
        var guest = await SeedAsync("guest@example.test");
        var events = Substitute.For<IEventPublisher>();
        var handler = new DeleteAccountHandler(_accounts, _signIns, new RevokedSignIns(_time), _time, events);

        // Act
        var onlyAdmin = await handler.HandleAsync(owner.Id, Cancel);
        var ordinary = await handler.HandleAsync(guest.Id, Cancel);
        var again = await handler.HandleAsync(guest.Id, Cancel);
        var second = await SeedAsync("second@example.test", isServerAdmin: true);
        var oneOfTwo = await handler.HandleAsync(owner.Id, Cancel);

        // Assert
        onlyAdmin.Error.Should().Be(AccountErrors.LastServerAdmin);
        ordinary.IsSuccess.Should().BeTrue();
        again.Error.Should().Be(AccountErrors.NotFound(guest.Id));
        oneOfTwo.IsSuccess.Should().BeTrue();
        _accounts.All.Should().ContainSingle().Which.Id.Should().Be(second.Id);
        await events.Received(2).PublishAsync(Arg.Any<AccountAccessChanged>(), Arg.Any<CancellationToken>());
        await events.Received(1).PublishAsync(Arg.Is<AccountAccessChanged>(e => e.AccountId == guest.Id), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that the right current password and a new one that meets the policy replace the stored hash.</summary>
    [Fact]
    public async Task ChangePassword_RightCurrentPassword_StoresTheNewHash()
    {
        // Arrange
        var account = await SeedAsync();
        _time.UtcNow = _start.AddMinutes(5);

        // Act
        var result = await new ChangePasswordHandler(_accounts, _policy, _hasher, _signIns, new RevokedSignIns(_time), _time).HandleAsync(account.Id, new(Password, NewPassword), cancellationToken: Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var stored = await _accounts.GetByIdAsync(account.Id, Cancel);
        stored!.PasswordHash.Should().Be("hash:" + NewPassword);
        stored.UpdatedAt.Should().Be(_start.AddMinutes(5));
        stored.Profiles.Should().BeEquivalentTo(account.Profiles);
    }

    /// <summary>
    /// Verifies that a caller who does not know the current password learns nothing: the answer is the sign-in error
    /// for a wrong, an empty, and an over-long password and for an unknown account, also when the new password would
    /// fail the policy, and nothing is written.
    /// </summary>
    /// <param name="current">What the caller sends as the current password.</param>
    /// <param name="knownAccount">Whether the account exists.</param>
    [Theory]
    [InlineData("Kriva-Lozinka-2026!", true)]
    [InlineData("", true)]
    [InlineData(Password, false)]
    public async Task ChangePassword_CurrentPasswordNotProven_ReturnsInvalidCredentials(string current, bool knownAccount)
    {
        // Arrange
        var account = await SeedAsync();
        var handler = new ChangePasswordHandler(_accounts, _policy, _hasher, _signIns, new RevokedSignIns(_time), _time);
        var writes = _accounts.Writes;

        // Act
        var result = await handler.HandleAsync(knownAccount ? account.Id : Guid.CreateVersion7(), new(current, "kratka"), cancellationToken: Cancel);
        var tooLong = await handler.HandleAsync(account.Id, new(new string('a', PasswordPolicy.MaxLength + 1), NewPassword), cancellationToken: Cancel);

        // Assert
        result.Error.Should().Be(AuthErrors.InvalidCredentials);
        tooLong.Error.Should().Be(AuthErrors.InvalidCredentials);
        _accounts.Writes.Should().Be(writes);
        _hasher.DidNotReceive().Hash("kratka");
    }

    /// <summary>Verifies that a new password that breaks the policy is refused after the current one was proven, and the old hash stays.</summary>
    [Fact]
    public async Task ChangePassword_NewPasswordBreaksThePolicy_ReturnsThePolicyError()
    {
        // Arrange
        var account = await SeedAsync();

        // Act
        var result = await new ChangePasswordHandler(_accounts, _policy, _hasher, _signIns, new RevokedSignIns(_time), _time).HandleAsync(account.Id, new(Password, "Password-12345678"), cancellationToken: Cancel);

        // Assert
        result.Error.Should().Be(PasswordErrors.TooCommon);
        (await _accounts.GetByIdAsync(account.Id, Cancel))!.PasswordHash.Should().Be("hash:" + Password);
    }

    /// <summary>Verifies that a reset stores the new hash and ends every sign-in of the account, including the ones a token holder has.</summary>
    [Fact]
    public async Task ResetPassword_KnownAccount_StoresTheHashAndEndsAllSignIns()
    {
        // Arrange
        var account = await SeedAsync();
        var ended = Guid.CreateVersion7();
        _signIns.RevokeAllAsync(account.Id, null, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([ended]);
        var revoked = new RevokedSignIns(_time);
        _time.UtcNow = _start.AddMinutes(5);

        // Act
        var result = await new ResetPasswordHandler(_accounts, _policy, _hasher, _signIns, revoked, _time).HandleAsync(account.Email, NewPassword, Cancel);

        // Assert
        result.Value.Should().Be(account.Id);
        (await _accounts.GetByIdAsync(account.Id, Cancel))!.PasswordHash.Should().Be("hash:" + NewPassword);
        await _signIns.Received(1).RevokeAllAsync(account.Id, null, _start.AddMinutes(5), Arg.Any<CancellationToken>());
        revoked.Contains(ended).Should().BeTrue();
    }

    /// <summary>Verifies that an unknown address and a password that breaks the policy change nothing.</summary>
    [Fact]
    public async Task ResetPassword_UnknownAccountOrWeakPassword_ChangesNothing()
    {
        // Arrange
        var account = await SeedAsync();
        var handler = new ResetPasswordHandler(_accounts, _policy, _hasher, _signIns, new RevokedSignIns(_time), _time);
        var writes = _accounts.Writes;

        // Act
        var unknown = await handler.HandleAsync("nitko@example.test", NewPassword, Cancel);
        var weak = await handler.HandleAsync(account.Email, "Password-12345678", Cancel);

        // Assert
        unknown.Error.Kind.Should().Be(Stratos.Core.Results.ErrorKind.NotFound);
        weak.Error.Should().Be(PasswordErrors.TooCommon);
        _accounts.Writes.Should().Be(writes);
        await _signIns.DidNotReceive().RevokeAllAsync(Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    private async Task<Account> SeedAsync(string email = "marko@example.test", bool isServerAdmin = false)
    {
        var profile = Profile.Create(_ids.NewId(), _ids.NewId(), "Marko", _start, isAccountAdmin: true).Value;
        var account = Account.Create(_ids.NewId(), email, "hash:" + Password, isServerAdmin, 2, "HR", [profile], _start).Value;
        (await _accounts.AddAsync(account, Cancel)).IsSuccess.Should().BeTrue();
        return account;
    }
}
