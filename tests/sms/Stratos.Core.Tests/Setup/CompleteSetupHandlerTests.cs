// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Accounts;
using Stratos.Core.Auth;
using Stratos.Core.Ids;
using Stratos.Core.Results;
using Stratos.Core.Server;
using Stratos.Core.Setup;
using Stratos.Core.Setup.Commands;
using Stratos.Sdk.Server;

namespace Stratos.Core.Tests.Setup;

/// <summary>Tests the first-run setup use case with a substitute store and hasher.</summary>
public sealed class CompleteSetupHandlerTests
{
    private const string Password = "Zelena-Jabuka-2026!";
    private static readonly DateTimeOffset _now = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    private readonly ISetupStore _store = Substitute.For<ISetupStore>();
    private readonly IPasswordHasher _hasher = Substitute.For<IPasswordHasher>();
    private readonly CompleteSetupHandler _handler;

    /// <summary>Creates the handler on a fixed clock, with a store that accepts the setup.</summary>
    public CompleteSetupHandlerTests()
    {
        _hasher.Hash(Password).Returns("hash-of-the-password");
        _store.CompleteAsync(Arg.Any<Account>(), Arg.Any<IReadOnlyList<ServerSetting>>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        var time = new FixedTimeProvider(_now);
        _handler = new(_store, new PasswordPolicy(["Password-12345678"]), _hasher, new UuidV7Generator(time), time);
    }

    /// <summary>
    /// Verifies what the first account is (DECISIONS.md D-16): the server admin, a household account without a stream
    /// limit, with one admin profile in the admin's language, the password stored only as its hash, and the four
    /// regional settings stored with it.
    /// </summary>
    [Fact]
    public async Task HandleAsync_ValidAnswers_StoresTheServerAdminAndTheSettings()
    {
        // Arrange
        Account? stored = null;
        IReadOnlyList<ServerSetting>? settings = null;
        _store.CompleteAsync(Arg.Do<Account>(account => stored = account), Arg.Do<IReadOnlyList<ServerSetting>>(list => settings = list), _now, Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        // Act
        var result = await _handler.HandleAsync(Request(), TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        stored.Should().NotBeNull();
        stored!.Email.Should().Be("ana@example.test");
        stored.PasswordHash.Should().Be("hash-of-the-password");
        stored.IsServerAdmin.Should().BeTrue();
        stored.IsHousehold.Should().BeTrue();
        stored.MaxConcurrentStreams.Should().Be(Account.UnlimitedStreams);
        stored.CreatedAt.Should().Be(_now);
        var profile = stored.Profiles.Should().ContainSingle().Subject;
        profile.Name.Should().Be("Ana");
        profile.IsAccountAdmin.Should().BeTrue();
        profile.Language.Should().Be("en-GB");
        profile.PinHash.Should().BeNull();
        result.Value.Should().Be(new SetupAdminResponse(stored.Id, profile.Id));
        settings.Should().Equal(RegionalSettings.Create("Europe/Zagreb", TimeFormat.TwentyFourHour, DateFormat.DayMonthYear, "hr").Value.ToSettings());
    }

    /// <summary>Verifies that a server with an account refuses, without hashing or storing anything.</summary>
    [Fact]
    public async Task HandleAsync_ServerAlreadySetUp_ReturnsAlreadyCompleted()
    {
        // Arrange
        _store.IsCompletedAsync(Arg.Any<CancellationToken>()).Returns(true);

        // Act
        var result = await _handler.HandleAsync(Request(), TestContext.Current.CancellationToken);

        // Assert
        result.Error.Should().Be(SetupErrors.AlreadyCompleted);
        NothingWasHashedOrStored();
    }

    /// <summary>Verifies that a caller who loses the race at the store gets the store's answer.</summary>
    [Fact]
    public async Task HandleAsync_AnotherCallerWasFirst_ReturnsAlreadyCompleted()
    {
        // Arrange
        _store.CompleteAsync(Arg.Any<Account>(), Arg.Any<IReadOnlyList<ServerSetting>>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure(SetupErrors.AlreadyCompleted));

        // Act
        var result = await _handler.HandleAsync(Request(), TestContext.Current.CancellationToken);

        // Assert
        result.Error.Should().Be(SetupErrors.AlreadyCompleted);
    }

    /// <summary>Verifies that every answer the policy or the domain refuses is reported before the password is hashed, and nothing is stored.</summary>
    /// <param name="field">Which answer is wrong.</param>
    /// <param name="value">The wrong answer.</param>
    /// <param name="expectedCode">The code of the error.</param>
    [Theory]
    [InlineData("password", "short", "password.tooShort")]
    [InlineData("password", "Password-12345678", "password.tooCommon")]
    [InlineData("timeZone", "Mars/Olympus", "regionalSettings.timeZoneInvalid")]
    [InlineData("serverLanguage", "hrvatski", "regionalSettings.languageInvalid")]
    [InlineData("profileName", "   ", "profile.nameInvalid")]
    [InlineData("adminLanguage", "EN", "profile.languageInvalid")]
    public async Task HandleAsync_AnswerRefused_ReturnsItsErrorAndStoresNothing(string field, string value, string expectedCode)
    {
        // Arrange
        var request = field switch
        {
            "password" => Request() with { Password = value },
            "timeZone" => Request() with { TimeZone = value },
            "serverLanguage" => Request() with { ServerLanguage = value },
            "profileName" => Request() with { ProfileName = value },
            _ => Request() with { AdminLanguage = value },
        };

        // Act
        var result = await _handler.HandleAsync(request, TestContext.Current.CancellationToken);

        // Assert
        result.Error.Code.Should().Be(expectedCode);
        result.Error.Kind.Should().Be(ErrorKind.Validation);
        NothingWasHashedOrStored();
    }

    /// <summary>Verifies that an e-mail address that is none is refused and nothing is stored.</summary>
    [Fact]
    public async Task HandleAsync_EmailInvalid_ReturnsEmailInvalidAndStoresNothing()
    {
        // Act
        var result = await _handler.HandleAsync(Request() with { Email = "ana" }, TestContext.Current.CancellationToken);

        // Assert
        result.Error.Should().Be(AccountErrors.EmailInvalid);
        await _store.DidNotReceiveWithAnyArgs().CompleteAsync(null!, null!, default, TestContext.Current.CancellationToken);
    }

    private static SetupAdminRequest Request() =>
        new(" Ana@Example.test ", Password, "Ana", "Europe/Zagreb", TimeFormat.TwentyFourHour, DateFormat.DayMonthYear, "hr", "en-GB");

    private void NothingWasHashedOrStored()
    {
        _hasher.DidNotReceiveWithAnyArgs().Hash(null!);
        _store.DidNotReceiveWithAnyArgs().CompleteAsync(null!, null!, default, TestContext.Current.CancellationToken);
    }
}
