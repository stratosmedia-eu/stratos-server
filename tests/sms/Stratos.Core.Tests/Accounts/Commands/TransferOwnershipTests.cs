// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Accounts;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Auth;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Events;
using Stratos.Sdk.Auth;

namespace Stratos.Core.Tests.Accounts.Commands;

/// <summary>The owner of the server (SSM-08.3): the lock against deletion and the ownership transfer.</summary>
public sealed class TransferOwnershipTests
{
    private const string Password = "Zelena-Jabuka-2026!";
    private static readonly DateTimeOffset _start = new(2026, 10, 30, 9, 0, 0, TimeSpan.Zero);

    private readonly InMemoryAccountRepository _accounts = new();
    private readonly FixedTimeProvider _time = new(_start);
    private readonly IPasswordHasher _hasher = Substitute.For<IPasswordHasher>();
    private readonly SignInThrottle _throttle;

    /// <summary>Creates a hasher whose hash of a password is <c>hash:</c> plus the password.</summary>
    public TransferOwnershipTests()
    {
        _throttle = new SignInThrottle(_time);
        _hasher.Verify(Arg.Any<string>(), Arg.Any<string?>())
            .Returns(call => call.ArgAt<string?>(1) == "hash:" + call.ArgAt<string>(0) ? PasswordCheck.Success : PasswordCheck.Failed);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that the owner's account cannot be deleted, even with other server admins around.</summary>
    [Fact]
    public async Task DeleteAccount_Owner_IsLockedEvenWithAnotherServerAdmin()
    {
        // Arrange
        var owner = await SeedAsync("owner@example.test", isServerAdmin: true, isOwner: true);
        await SeedAsync("second@example.test", isServerAdmin: true);
        var handler = new DeleteAccountHandler(_accounts, Substitute.For<ISignInStore>(), new RevokedSignIns(_time), _time, Substitute.For<IEventPublisher>());

        // Act
        var result = await handler.HandleAsync(owner.Id, Cancel);

        // Assert
        result.Error.Should().Be(AccountErrors.OwnerLocked);
        _accounts.All.Should().HaveCount(2);
    }

    /// <summary>Verifies that the owner hands the role to another server admin and becomes a normal server admin.</summary>
    [Fact]
    public async Task Transfer_OwnerWithRightPassword_MovesTheRole()
    {
        // Arrange
        var owner = await SeedAsync("owner@example.test", isServerAdmin: true, isOwner: true);
        var next = await SeedAsync("next@example.test", isServerAdmin: true);

        // Act
        var result = await Handler().HandleAsync(owner.Id, next.Id, new TransferOwnershipRequest(Password), "192.168.1.5", Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        (await _accounts.GetByIdAsync(owner.Id, Cancel))!.IsOwner.Should().BeFalse();
        (await _accounts.GetByIdAsync(owner.Id, Cancel))!.IsServerAdmin.Should().BeTrue();
        (await _accounts.GetByIdAsync(next.Id, Cancel))!.IsOwner.Should().BeTrue();
        _accounts.All.Count(account => account.IsOwner).Should().Be(1);
    }

    /// <summary>Verifies that a server admin who is not the owner cannot start a transfer.</summary>
    [Fact]
    public async Task Transfer_CallerIsNotOwner_IsRefused()
    {
        // Arrange
        await SeedAsync("owner@example.test", isServerAdmin: true, isOwner: true);
        var admin = await SeedAsync("admin@example.test", isServerAdmin: true);

        // Act
        var result = await Handler().HandleAsync(admin.Id, admin.Id, new TransferOwnershipRequest(Password), null, Cancel);

        // Assert
        result.Error.Should().Be(AccountErrors.NotOwner);
    }

    /// <summary>Verifies that a wrong password changes nothing and that repeated wrong passwords are slowed down.</summary>
    [Fact]
    public async Task Transfer_WrongPassword_IsRefusedAndThenSlowedDown()
    {
        // Arrange
        var owner = await SeedAsync("owner@example.test", isServerAdmin: true, isOwner: true);
        var next = await SeedAsync("next@example.test", isServerAdmin: true);
        var handler = Handler();

        // Act
        for (var i = 0; i < SignInThrottle.FreeFailuresPerAddress; i++)
        {
            (await handler.HandleAsync(owner.Id, next.Id, new TransferOwnershipRequest("wrong"), "192.168.1.5", Cancel)).Error.Should().Be(AccountErrors.OwnerPasswordWrong);
        }

        var slowed = await handler.HandleAsync(owner.Id, next.Id, new TransferOwnershipRequest("wrong"), "192.168.1.5", Cancel);

        // Assert
        slowed.Error.Should().Be(AuthErrors.TooManyAttempts);
        (await _accounts.GetByIdAsync(owner.Id, Cancel))!.IsOwner.Should().BeTrue();
    }

    /// <summary>Verifies that the target must be another server admin that exists.</summary>
    [Fact]
    public async Task Transfer_TargetIsGuestSelfOrMissing_IsRefused()
    {
        // Arrange
        var owner = await SeedAsync("owner@example.test", isServerAdmin: true, isOwner: true);
        var guest = await SeedAsync("guest@example.test");
        var handler = Handler();
        var missing = Guid.CreateVersion7();

        // Act
        var toGuest = await handler.HandleAsync(owner.Id, guest.Id, new TransferOwnershipRequest(Password), null, Cancel);
        var toSelf = await handler.HandleAsync(owner.Id, owner.Id, new TransferOwnershipRequest(Password), null, Cancel);
        var toMissing = await handler.HandleAsync(owner.Id, missing, new TransferOwnershipRequest(Password), null, Cancel);

        // Assert
        toGuest.Error.Should().Be(AccountErrors.TransferTargetInvalid);
        toSelf.Error.Should().Be(AccountErrors.TransferTargetInvalid);
        toMissing.Error.Should().Be(AccountErrors.NotFound(missing));
        (await _accounts.GetByIdAsync(owner.Id, Cancel))!.IsOwner.Should().BeTrue();
    }

    /// <summary>Verifies that after a transfer the new owner is locked and the old owner is an ordinary admin that may be deleted.</summary>
    [Fact]
    public async Task Transfer_Completed_NewOwnerIsLockedAndOldOwnerCanBeDeleted()
    {
        // Arrange
        var owner = await SeedAsync("owner@example.test", isServerAdmin: true, isOwner: true);
        var next = await SeedAsync("next@example.test", isServerAdmin: true);
        await Handler().HandleAsync(owner.Id, next.Id, new TransferOwnershipRequest(Password), null, Cancel);
        var delete = new DeleteAccountHandler(_accounts, Substitute.For<ISignInStore>(), new RevokedSignIns(_time), _time, Substitute.For<IEventPublisher>());

        // Act
        var newOwner = await delete.HandleAsync(next.Id, Cancel);
        var oldOwner = await delete.HandleAsync(owner.Id, Cancel);

        // Assert
        newOwner.Error.Should().Be(AccountErrors.OwnerLocked);
        oldOwner.IsSuccess.Should().BeTrue();
        _accounts.All.Should().ContainSingle().Which.Id.Should().Be(next.Id);
    }

    /// <summary>Verifies the recovery handler: it makes a server admin the owner when there is none and refuses otherwise.</summary>
    [Fact]
    public async Task SetOwner_OnlyWithoutOwner_AndForAServerAdmin()
    {
        // Arrange
        var admin = await SeedAsync("admin@example.test", isServerAdmin: true);
        var guest = await SeedAsync("guest@example.test");
        var other = await SeedAsync("other@example.test", isServerAdmin: true);
        var handler = new SetOwnerHandler(_accounts, _time);

        // Act
        var forGuest = await handler.HandleAsync(guest.Email, Cancel);
        var unknown = await handler.HandleAsync("nobody@example.test", Cancel);
        var forAdmin = await handler.HandleAsync(admin.Email, Cancel);
        var again = await handler.HandleAsync(other.Email, Cancel);

        // Assert
        forGuest.Error.Should().Be(AccountErrors.OwnerNotSettable);
        unknown.Error.Code.Should().Be("account.notFound");
        forAdmin.Value.Should().Be(admin.Id);
        again.Error.Should().Be(AccountErrors.OwnerNotSettable);
        _accounts.All.Count(account => account.IsOwner).Should().Be(1);
    }

    /// <summary>Verifies the answers when the database moves nothing: a target that vanished is not found, a lost owner role is NotOwner, and a delete that lost a race to a transfer is the owner lock.</summary>
    [Fact]
    public async Task Races_NothingMovedOrDeleted_AnswerWhatHappened()
    {
        // Arrange
        var owner = Account.Create(Guid.CreateVersion7(), "owner@example.test", "hash:" + Password, true, 2, "HR", [Profile.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "Marko", _start, isAccountAdmin: true).Value], _start, isOwner: true).Value;
        var target = Account.Create(Guid.CreateVersion7(), "t@example.test", "x", true, 2, "HR", [Profile.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "T", _start, isAccountAdmin: true).Value], _start).Value;
        var repository = Substitute.For<IAccountRepository>();
        repository.GetByIdAsync(owner.Id, Arg.Any<CancellationToken>()).Returns(owner);
        repository.GetByIdAsync(target.Id, Arg.Any<CancellationToken>()).Returns(target);
        repository.TransferOwnershipAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(false);
        var handler = new TransferOwnershipHandler(repository, _hasher, _throttle, _time);

        // Act: the first call finds the target again after the failed move, the second call only before it
        var stillThere = await handler.HandleAsync(owner.Id, target.Id, new TransferOwnershipRequest(Password), null, Cancel);
        var reads = 0;
        repository.GetByIdAsync(target.Id, Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(++reads == 1 ? target : null));
        var gone = await handler.HandleAsync(owner.Id, target.Id, new TransferOwnershipRequest(Password), null, Cancel);

        // Assert
        stillThere.Error.Should().Be(AccountErrors.NotOwner);
        gone.Error.Should().Be(AccountErrors.NotFound(target.Id));
    }

    private TransferOwnershipHandler Handler() => new(_accounts, _hasher, _throttle, _time);

    private async Task<Account> SeedAsync(string email, bool isServerAdmin = false, bool isOwner = false)
    {
        var profile = Profile.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "Marko", _start, isAccountAdmin: true).Value;
        var account = Account.Create(Guid.CreateVersion7(), email, "hash:" + Password, isServerAdmin, 2, "HR", [profile], _start, isOwner: isOwner).Value;
        (await _accounts.AddAsync(account, Cancel)).IsSuccess.Should().BeTrue();
        return account;
    }
}
