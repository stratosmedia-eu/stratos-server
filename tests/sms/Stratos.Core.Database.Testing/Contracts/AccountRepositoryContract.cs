// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Accounts;
using Stratos.Core.Playback;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IAccountRepository"/> must have on every database provider (DB-05).
/// Each provider's test project derives one class from it.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class AccountRepositoryContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _created = new(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that a stored account comes back with every field and all of its profiles.</summary>
    [Fact]
    public async Task AddAsync_AccountWithProfiles_ComesBackFromGetById()
    {
        // Arrange
        var repository = await GetAsync<IAccountRepository>();
        var kid = Profile.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "Mia", _created, pinHash: "pin-hash", pinKey: "pin-key", isKid: true).Value;
        var account = Account.Create(
            Guid.CreateVersion7(),
            $"{Guid.CreateVersion7():N}@example.test",
            "password-hash",
            isServerAdmin: true,
            maxConcurrentStreams: 4,
            ratingCountry: "HR",
            [TestDataFactory.CreateProfile(isAccountAdmin: true), kid],
            _created).Value;

        // Act
        var result = await repository.AddAsync(account, Cancel);
        var stored = await repository.GetByIdAsync(account.Id, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        stored.Should().BeEquivalentTo(account, options => options.WithoutStrictOrdering().Excluding(each => each.Path.EndsWith("AvatarId", StringComparison.Ordinal)));
    }

    /// <summary>
    /// Verifies the fields of DECISIONS.md D-16: a household account with no stream limit (0) and profiles with and
    /// without a language of their own come back unchanged, and a later update can change them.
    /// </summary>
    [Fact]
    public async Task AddAsync_HouseholdAccountWithUnlimitedStreamsAndProfileLanguages_RoundTrips()
    {
        // Arrange
        var repository = await GetAsync<IAccountRepository>();
        var admin = Profile.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "Ana", _created, isAccountAdmin: true, language: "hr").Value;
        var guest = Profile.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "Ivo", _created, language: "en-GB").Value;
        var followsServer = Profile.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "Mia", _created, isKid: true).Value;
        var account = Account.Create(
            Guid.CreateVersion7(),
            $"{Guid.CreateVersion7():N}@example.test",
            "password-hash",
            isServerAdmin: true,
            maxConcurrentStreams: Account.UnlimitedStreams,
            ratingCountry: "HR",
            [admin, guest, followsServer],
            _created,
            isHousehold: true).Value;

        // Act
        await repository.AddAsync(account, Cancel);
        var stored = await repository.GetByIdAsync(account.Id, Cancel);
        var changed = Account.Create(
            account.Id, account.Email, account.PasswordHash, account.IsServerAdmin, 3, account.RatingCountry,
            [admin, Profile.Create(guest.Id, guest.HouseholdProfileId, guest.Name, _created, language: null, updatedAt: _created.AddMinutes(1)).Value],
            _created, _created.AddMinutes(1), isHousehold: false, allowsRemoteSignIn: true).Value;
        await repository.UpdateAsync(changed, Cancel);
        var updated = await repository.GetByIdAsync(account.Id, Cancel);

        // Assert
        stored.Should().BeEquivalentTo(account, options => options.WithoutStrictOrdering().Excluding(each => each.Path.EndsWith("AvatarId", StringComparison.Ordinal)));
        stored!.IsHousehold.Should().BeTrue();
        stored.AllowsRemoteSignIn.Should().BeFalse();
        stored.MaxConcurrentStreams.Should().Be(0);
        stored.Profiles.Select(profile => profile.Language).Should().BeEquivalentTo(["hr", "en-GB", null]);
        updated.Should().BeEquivalentTo(changed, options => options.WithoutStrictOrdering().Excluding(each => each.Path.EndsWith("AvatarId", StringComparison.Ordinal)));
        updated!.IsHousehold.Should().BeFalse();
        updated.AllowsRemoteSignIn.Should().BeTrue();
        updated.Profiles.Single(profile => profile.Id == guest.Id).Language.Should().BeNull();
    }

    /// <summary>Verifies that an account nobody stored is not found by any of the three lookups.</summary>
    [Fact]
    public async Task Get_UnknownAccount_ReturnsNull()
    {
        // Arrange
        var repository = await GetAsync<IAccountRepository>();

        // Act
        var byId = await repository.GetByIdAsync(Guid.CreateVersion7(), Cancel);
        var byEmail = await repository.GetByEmailAsync("nobody@example.test", Cancel);
        var byProfile = await repository.GetByProfileIdAsync(Guid.CreateVersion7(), Cancel);

        // Assert
        byId.Should().BeNull();
        byEmail.Should().BeNull();
        byProfile.Should().BeNull();
    }

    /// <summary>Verifies that the e-mail lookup ignores case, as the sign-in will.</summary>
    [Fact]
    public async Task GetByEmailAsync_AddressInOtherCase_FindsTheAccount()
    {
        // Arrange
        var repository = await GetAsync<IAccountRepository>();
        var account = await SeedAccountAsync();

        // Act
        var found = await repository.GetByEmailAsync(account.Email.ToUpperInvariant(), Cancel);

        // Assert
        found.Should().BeEquivalentTo(account, options => options.WithoutStrictOrdering().Excluding(each => each.Path.EndsWith("AvatarId", StringComparison.Ordinal)));
    }

    /// <summary>Verifies that a profile leads to its account, with all the account's profiles.</summary>
    [Fact]
    public async Task GetByProfileIdAsync_ProfileOfAnAccount_ReturnsTheWholeAccount()
    {
        // Arrange
        var repository = await GetAsync<IAccountRepository>();
        var account = await SeedAccountAsync(extraProfiles: 2);
        await SeedAccountAsync(extraProfiles: 1);

        // Act
        var found = await repository.GetByProfileIdAsync(account.Profiles[2].Id, Cancel);

        // Assert
        found.Should().BeEquivalentTo(account, options => options.WithoutStrictOrdering().Excluding(each => each.Path.EndsWith("AvatarId", StringComparison.Ordinal)));
    }

    /// <summary>Verifies that an e-mail address is used once, and that the failed add leaves no profile behind.</summary>
    [Fact]
    public async Task AddAsync_EmailAlreadyUsed_ReturnsEmailTakenAndStoresNothing()
    {
        // Arrange
        var repository = await GetAsync<IAccountRepository>();
        var existing = await SeedAccountAsync();
        var profile = TestDataFactory.CreateProfile(isAccountAdmin: true);
        var duplicate = Account.Create(Guid.CreateVersion7(), existing.Email, "password-hash", false, 2, null, [profile], _created).Value;

        // Act
        var result = await repository.AddAsync(duplicate, Cancel);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(AccountErrors.EmailTaken);
        (await repository.GetByProfileIdAsync(profile.Id, Cancel)).Should().BeNull();
    }

    /// <summary>
    /// Verifies that an update replaces the account and its profiles: a profile that stays is changed in place, a
    /// new one arrives, a removed one goes with its playback states, and the states of the kept ones stay.
    /// </summary>
    [Fact]
    public async Task UpdateAsync_ProfilesChanged_ReplacesAccountAndKeepsStatesOfKeptProfiles()
    {
        // Arrange
        var repository = await GetAsync<IAccountRepository>();
        var states = await GetAsync<IPlaybackStateRepository>();
        var account = await SeedAccountAsync(extraProfiles: 2);
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        var (admin, kept, removed) = (account.Profiles[0], account.Profiles[1], account.Profiles[2]);
        await states.SaveAsync(PlaybackState.Create(kept.Id, item.Id, 1_000).Value, Cancel);
        await states.SaveAsync(PlaybackState.Create(removed.Id, item.Id, 2_000).Value, Cancel);
        var renamedAdmin = Profile.Create(admin.Id, admin.HouseholdProfileId, "Parent", admin.CreatedAt, "pin-hash", isAccountAdmin: true, updatedAt: _created.AddDays(1), pinKey: "pin-key").Value;
        var added = TestDataFactory.CreateProfile();
        var changed = Account.Create(
            account.Id,
            $"{Guid.CreateVersion7():N}@example.test",
            "new-hash",
            isServerAdmin: true,
            maxConcurrentStreams: 5,
            ratingCountry: "DE",
            [renamedAdmin, kept, added],
            account.CreatedAt,
            _created.AddDays(1)).Value;

        // Act
        var result = await repository.UpdateAsync(changed, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        (await repository.GetByIdAsync(account.Id, Cancel)).Should().BeEquivalentTo(changed, options => options.WithoutStrictOrdering().Excluding(each => each.Path.EndsWith("AvatarId", StringComparison.Ordinal)));
        (await states.GetAsync(kept.Id, item.Id, Cancel)).Should().NotBeNull();
        (await states.GetAsync(removed.Id, item.Id, Cancel)).Should().BeNull();
    }

    /// <summary>Verifies that updating an account nobody stored reports it as missing.</summary>
    [Fact]
    public async Task UpdateAsync_UnknownAccount_ReturnsNotFound()
    {
        // Arrange
        var repository = await GetAsync<IAccountRepository>();
        var account = TestDataFactory.CreateAccount();

        // Act
        var result = await repository.UpdateAsync(account, Cancel);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(AccountErrors.NotFound(account.Id));
    }

    /// <summary>Verifies that an account cannot take the e-mail address of another, and stays as it was.</summary>
    [Fact]
    public async Task UpdateAsync_EmailOfAnotherAccount_ReturnsEmailTakenAndChangesNothing()
    {
        // Arrange
        var repository = await GetAsync<IAccountRepository>();
        var other = await SeedAccountAsync();
        var account = await SeedAccountAsync();
        var changed = Account.Create(
            account.Id, other.Email, account.PasswordHash, account.IsServerAdmin, account.MaxConcurrentStreams, account.RatingCountry, account.Profiles, account.CreatedAt).Value;

        // Act
        var result = await repository.UpdateAsync(changed, Cancel);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(AccountErrors.EmailTaken);
        (await repository.GetByIdAsync(account.Id, Cancel)).Should().BeEquivalentTo(account, options => options.WithoutStrictOrdering().Excluding(each => each.Path.EndsWith("AvatarId", StringComparison.Ordinal)));
    }

    /// <summary>Verifies that deleting an account deletes its profiles and their playback states.</summary>
    [Fact]
    public async Task DeleteAsync_AccountWithProfilesAndStates_DeletesAll()
    {
        // Arrange
        var repository = await GetAsync<IAccountRepository>();
        var states = await GetAsync<IPlaybackStateRepository>();
        var account = await SeedAccountAsync(extraProfiles: 1);
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        await states.SaveAsync(PlaybackState.Create(account.Profiles[1].Id, item.Id, 1_000).Value, Cancel);

        // Act
        var deleted = await repository.DeleteAsync(account.Id, Cancel);

        // Assert
        deleted.Should().BeTrue();
        (await repository.GetByIdAsync(account.Id, Cancel)).Should().BeNull();
        (await repository.GetByProfileIdAsync(account.Profiles[1].Id, Cancel)).Should().BeNull();
        await using var connection = await OpenConnectionAsync();
        (await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT count(*) FROM playback_states WHERE media_item_id = @Id", new { item.Id }, cancellationToken: Cancel))).Should().Be(0);
    }

    /// <summary>Verifies that deleting an account nobody stored reports false.</summary>
    [Fact]
    public async Task DeleteAsync_UnknownId_ReturnsFalse()
    {
        // Arrange
        var repository = await GetAsync<IAccountRepository>();

        // Act
        var deleted = await repository.DeleteAsync(Guid.CreateVersion7(), Cancel);

        // Assert
        deleted.Should().BeFalse();
    }

    /// <summary>Verifies that the owner role moves from the owner to another server admin, and only there.</summary>
    [Fact]
    public async Task TransferOwnershipAsync_FromOwnerToServerAdmin_MovesTheRole()
    {
        // Arrange
        var repository = await GetAsync<IAccountRepository>();
        await ClearOwnersAsync();
        var owner = await AddAccountAsync(repository, isServerAdmin: true, isOwner: true);
        var other = await AddAccountAsync(repository, isServerAdmin: true);

        // Act
        var moved = await repository.TransferOwnershipAsync(owner.Id, other.Id, _created.AddHours(1), Cancel);

        // Assert
        moved.Should().BeTrue();
        (await repository.GetByIdAsync(owner.Id, Cancel))!.IsOwner.Should().BeFalse();
        (await repository.GetByIdAsync(owner.Id, Cancel))!.IsServerAdmin.Should().BeTrue();
        (await repository.GetByIdAsync(other.Id, Cancel))!.IsOwner.Should().BeTrue();
    }

    /// <summary>Verifies that a transfer asked by an account that is no owner, or aimed at an account that is no server admin, changes nothing.</summary>
    [Fact]
    public async Task TransferOwnershipAsync_NotFromOwnerOrNotToServerAdmin_ReturnsFalseAndChangesNothing()
    {
        // Arrange
        var repository = await GetAsync<IAccountRepository>();
        await ClearOwnersAsync();
        var owner = await AddAccountAsync(repository, isServerAdmin: true, isOwner: true);
        var admin = await AddAccountAsync(repository, isServerAdmin: true);
        var guest = await AddAccountAsync(repository, isServerAdmin: false);

        // Act
        var fromNonOwner = await repository.TransferOwnershipAsync(admin.Id, owner.Id, _created, Cancel);
        var toGuest = await repository.TransferOwnershipAsync(owner.Id, guest.Id, _created, Cancel);

        // Assert
        fromNonOwner.Should().BeFalse();
        toGuest.Should().BeFalse();
        (await repository.GetByIdAsync(owner.Id, Cancel))!.IsOwner.Should().BeTrue();
        (await repository.GetByIdAsync(admin.Id, Cancel))!.IsOwner.Should().BeFalse();
        (await repository.GetByIdAsync(guest.Id, Cancel))!.IsOwner.Should().BeFalse();
    }

    /// <summary>Verifies that the database itself allows one owner only.</summary>
    [Fact]
    public async Task AddAsync_SecondOwner_IsRefusedByTheDatabase()
    {
        // Arrange
        var repository = await GetAsync<IAccountRepository>();
        await ClearOwnersAsync();
        await AddAccountAsync(repository, isServerAdmin: true, isOwner: true);

        // Act
        var second = async () => await AddAccountAsync(repository, isServerAdmin: true, isOwner: true);

        // Assert
        await second.Should().ThrowAsync<Exception>();
    }

    /// <summary>Verifies that an update of a stale copy never writes the owner role: the new owner stays the owner.</summary>
    [Fact]
    public async Task UpdateAsync_StaleCopyAfterTransfer_KeepsTheNewOwner()
    {
        // Arrange
        var repository = await GetAsync<IAccountRepository>();
        await ClearOwnersAsync();
        var owner = await AddAccountAsync(repository, isServerAdmin: true, isOwner: true);
        var other = await AddAccountAsync(repository, isServerAdmin: true);
        var staleCopy = (await repository.GetByIdAsync(other.Id, Cancel))!;
        var staleOwner = (await repository.GetByIdAsync(owner.Id, Cancel))!;
        await repository.TransferOwnershipAsync(owner.Id, other.Id, _created.AddHours(1), Cancel);

        // Act
        var updatedNewOwner = await repository.UpdateAsync(staleCopy.WithAllLibraries(true, _created.AddHours(2)), Cancel);
        var updatedOldOwner = await repository.UpdateAsync(staleOwner.WithAllLibraries(true, _created.AddHours(2)), Cancel);

        // Assert
        updatedNewOwner.IsSuccess.Should().BeTrue();
        updatedOldOwner.IsSuccess.Should().BeTrue();
        (await repository.GetByIdAsync(other.Id, Cancel))!.IsOwner.Should().BeTrue();
        (await repository.GetByIdAsync(owner.Id, Cancel))!.IsOwner.Should().BeFalse();
    }

    /// <summary>Verifies that the owner's row is never deleted by the repository, whatever the caller checked before.</summary>
    [Fact]
    public async Task DeleteAsync_Owner_ReturnsFalseAndKeepsTheAccount()
    {
        // Arrange
        var repository = await GetAsync<IAccountRepository>();
        await ClearOwnersAsync();
        var owner = await AddAccountAsync(repository, isServerAdmin: true, isOwner: true);

        // Act
        var deleted = await repository.DeleteAsync(owner.Id, Cancel);

        // Assert
        deleted.Should().BeFalse();
        (await repository.GetByIdAsync(owner.Id, Cancel))!.IsOwner.Should().BeTrue();
    }

    /// <summary>Verifies the recovery: a server admin becomes the owner when there is none, and never when there is one or the account is no admin.</summary>
    [Fact]
    public async Task SetOwnerIfNoneAsync_OnlyWhenNoOwnerExistsAndTheAccountIsAServerAdmin()
    {
        // Arrange
        var repository = await GetAsync<IAccountRepository>();
        await ClearOwnersAsync();
        var admin = await AddAccountAsync(repository, isServerAdmin: true);
        var guest = await AddAccountAsync(repository, isServerAdmin: false);
        var second = await AddAccountAsync(repository, isServerAdmin: true);

        // Act
        var guestFirst = await repository.SetOwnerIfNoneAsync(guest.Id, _created, Cancel);
        var adminTakes = await repository.SetOwnerIfNoneAsync(admin.Id, _created, Cancel);
        var secondRefused = await repository.SetOwnerIfNoneAsync(second.Id, _created, Cancel);

        // Assert
        guestFirst.Should().BeFalse();
        adminTakes.Should().BeTrue();
        secondRefused.Should().BeFalse();
        (await repository.GetByIdAsync(admin.Id, Cancel))!.IsOwner.Should().BeTrue();
        (await repository.GetByIdAsync(second.Id, Cancel))!.IsOwner.Should().BeFalse();
    }

    /// <summary>Verifies PROF-12: a first PIN is stored only while the profile has none (the second of two requests changes nothing), and only in the profile's own account.</summary>
    [Fact]
    public async Task SetFirstPinAsync_OnlyWhileTheProfileHasNoPin()
    {
        // Arrange
        var repository = await GetAsync<IAccountRepository>();
        var account = await AddAccountAsync(repository, isServerAdmin: false);
        var other = await AddAccountAsync(repository, isServerAdmin: false);
        var profileId = account.Profiles[0].Id;

        // Act
        var foreign = await repository.SetFirstPinAsync(other.Id, profileId, "hash-1", "key-1", _created, Cancel);
        var first = await repository.SetFirstPinAsync(account.Id, profileId, "hash-1", "key-1", _created, Cancel);
        var second = await repository.SetFirstPinAsync(account.Id, profileId, "hash-2", "key-2", _created, Cancel);

        // Assert
        foreign.Should().BeFalse();
        first.Should().BeTrue();
        second.Should().BeFalse();
        (await repository.GetByIdAsync(account.Id, Cancel))!.Profiles[0].PinHash.Should().Be("hash-1");
    }

    /// <summary>Verifies the rule of the owner's handover: afterwards the new owner's row is protected and the old owner's row can be deleted, and a transfer to an account that is gone changes nothing.</summary>
    [Fact]
    public async Task TransferOwnershipAsync_Completed_ProtectsTheNewOwnerAndFreesTheOldOne()
    {
        // Arrange
        var repository = await GetAsync<IAccountRepository>();
        await ClearOwnersAsync();
        var owner = await AddAccountAsync(repository, isServerAdmin: true, isOwner: true);
        var next = await AddAccountAsync(repository, isServerAdmin: true);
        var gone = Guid.CreateVersion7();

        // Act
        var toMissing = await repository.TransferOwnershipAsync(owner.Id, gone, _created, Cancel);
        var stillOwner = (await repository.GetByIdAsync(owner.Id, Cancel))!.IsOwner;
        await repository.TransferOwnershipAsync(owner.Id, next.Id, _created.AddHours(1), Cancel);
        var deletedNewOwner = await repository.DeleteAsync(next.Id, Cancel);
        var deletedOldOwner = await repository.DeleteAsync(owner.Id, Cancel);

        // Assert
        toMissing.Should().BeFalse();
        stillOwner.Should().BeTrue();
        deletedNewOwner.Should().BeFalse();
        deletedOldOwner.Should().BeTrue();
        (await repository.GetByIdAsync(next.Id, Cancel))!.IsOwner.Should().BeTrue();
    }

    private async Task ClearOwnersAsync()
    {
        await using var connection = await OpenConnectionAsync();
        await connection.ExecuteAsync(new CommandDefinition("UPDATE accounts SET is_owner = @No", new { No = false }, cancellationToken: Cancel));
    }

    private static async Task<Account> AddAccountAsync(IAccountRepository repository, bool isServerAdmin, bool isOwner = false)
    {
        var account = Account.Create(
            Guid.CreateVersion7(),
            $"{Guid.CreateVersion7():N}@example.test",
            "password-hash",
            isServerAdmin,
            maxConcurrentStreams: 2,
            ratingCountry: null,
            [TestDataFactory.CreateProfile(isAccountAdmin: true)],
            _created,
            isOwner: isOwner).Value;
        (await repository.AddAsync(account, Cancel)).IsSuccess.Should().BeTrue();
        return account;
    }
}
