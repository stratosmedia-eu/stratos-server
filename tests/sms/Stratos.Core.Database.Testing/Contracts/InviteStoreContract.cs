// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Invites;
using Stratos.Sdk.Paging;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IInviteStore"/> must have on every database provider (PROF-01): round trips, single use in one
/// transaction with the new account, and rows kept as the audit record. Each provider's test project derives one class.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class InviteStoreContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _created = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that a guest invite comes back by identifier and by code hash with every field and its libraries.</summary>
    [Fact]
    public async Task AddAsync_GuestInvite_ComesBackByIdAndByHash()
    {
        // Arrange
        var store = await GetAsync<IInviteStore>();
        var library = await SeedLibraryAsync();
        var admin = await SeedAccountAsync();
        var invite = NewInvite(admin.Id, libraryIds: [library.Id], note: "For Marko");

        // Act
        await store.AddAsync(invite, Cancel);
        var byId = await store.GetByIdAsync(invite.Id, Cancel);
        var byHash = await store.FindByCodeHashAsync(invite.CodeHash, Cancel);

        // Assert
        byId.Should().BeEquivalentTo(invite);
        byHash.Should().BeEquivalentTo(invite);
        (await store.FindByCodeHashAsync(InviteCode.New().Hash, Cancel)).Should().BeNull();
    }

    /// <summary>
    /// Verifies a redeem: the account is stored with the invite's libraries, the invite is marked used with the account,
    /// and a second redeem of the same invite stores nothing and gets <see cref="InviteErrors.Invalid"/>.
    /// </summary>
    [Fact]
    public async Task RedeemAsync_PendingInvite_CreatesTheAccountOnce()
    {
        // Arrange
        var store = await GetAsync<IInviteStore>();
        var library = await SeedLibraryAsync();
        var admin = await SeedAccountAsync();
        var invite = NewInvite(admin.Id, libraryIds: [library.Id]);
        await store.AddAsync(invite, Cancel);
        var first = TestDataFactory.CreateAccount(hasAllLibraries: false);
        var second = TestDataFactory.CreateAccount(hasAllLibraries: false);

        // Act
        var redeemed = await store.RedeemAsync(invite.Id, first, _created.AddHours(1), Cancel);
        var again = await store.RedeemAsync(invite.Id, second, _created.AddHours(2), Cancel);

        // Assert
        redeemed.IsSuccess.Should().BeTrue();
        again.Error.Should().Be(InviteErrors.Invalid);
        var accounts = await GetAsync<IAccountRepository>();
        (await accounts.GetByIdAsync(first.Id, Cancel)).Should().NotBeNull();
        (await accounts.GetByIdAsync(second.Id, Cancel)).Should().BeNull();
        (await (await GetAsync<ILibraryAccessStore>()).GetLibraryIdsAsync(first.Id, Cancel)).Should().Equal(library.Id);
        var stored = await store.GetByIdAsync(invite.Id, Cancel);
        stored!.RedeemedAt.Should().Be(_created.AddHours(1));
        stored.RedeemedAccountId.Should().Be(first.Id);
    }

    /// <summary>Verifies that an e-mail address in use stores nothing and leaves the invite unused for another try.</summary>
    [Fact]
    public async Task RedeemAsync_EmailTaken_LeavesTheInviteUnused()
    {
        // Arrange
        var store = await GetAsync<IInviteStore>();
        var admin = await SeedAccountAsync();
        var invite = NewInvite(admin.Id);
        await store.AddAsync(invite, Cancel);
        var clash = Account.Create(Guid.CreateVersion7(), admin.Email, "hash", false, 2, null, [TestDataFactory.CreateProfile(isAccountAdmin: true)], _created).Value;

        // Act
        var result = await store.RedeemAsync(invite.Id, clash, _created.AddHours(1), Cancel);

        // Assert
        result.Error.Should().Be(AccountErrors.EmailTaken);
        (await store.GetByIdAsync(invite.Id, Cancel))!.RedeemedAt.Should().BeNull();
        (await (await GetAsync<IAccountRepository>()).GetByIdAsync(clash.Id, Cancel)).Should().BeNull();
    }

    /// <summary>Verifies that an expired or revoked invite cannot be redeemed, and that revoking works once and only before use.</summary>
    [Fact]
    public async Task RedeemAsync_ExpiredOrRevoked_IsInvalid()
    {
        // Arrange
        var store = await GetAsync<IInviteStore>();
        var admin = await SeedAccountAsync();
        var expiring = NewInvite(admin.Id);
        var revoked = NewInvite(admin.Id);
        await store.AddAsync(expiring, Cancel);
        await store.AddAsync(revoked, Cancel);

        // Act
        var firstRevoke = await store.RevokeAsync(revoked.Id, _created.AddMinutes(5), Cancel);
        var secondRevoke = await store.RevokeAsync(revoked.Id, _created.AddMinutes(6), Cancel);
        var afterExpiry = await store.RedeemAsync(expiring.Id, TestDataFactory.CreateAccount(), expiring.ExpiresAt, Cancel);
        var afterRevoke = await store.RedeemAsync(revoked.Id, TestDataFactory.CreateAccount(), _created.AddHours(1), Cancel);

        // Assert
        firstRevoke.Should().BeTrue();
        secondRevoke.Should().BeFalse();
        afterExpiry.Error.Should().Be(InviteErrors.Invalid);
        afterRevoke.Error.Should().Be(InviteErrors.Invalid);
        (await store.GetByIdAsync(revoked.Id, Cancel))!.RevokedAt.Should().Be(_created.AddMinutes(5));
    }

    /// <summary>Verifies that the list is newest first, paged, with the total, and that a household invite keeps all libraries.</summary>
    [Fact]
    public async Task ListAsync_SeveralInvites_NewestFirstWithTotal()
    {
        // Arrange
        var store = await GetAsync<IInviteStore>();
        var admin = await SeedAccountAsync();
        var (before, _) = await store.ListAsync(new PageRequest(1, 100), Cancel);
        var older = NewInvite(admin.Id, createdAt: _created.AddDays(1));
        var newer = NewInvite(admin.Id, createdAt: _created.AddDays(2), household: true);
        await store.AddAsync(older, Cancel);
        await store.AddAsync(newer, Cancel);

        // Act
        var (page, total) = await store.ListAsync(new PageRequest(1, 100), Cancel);

        // Assert
        total.Should().Be(before.Count + 2);
        var ours = page.Where(each => each.Id == older.Id || each.Id == newer.Id).ToArray();
        ours.Select(each => each.Id).Should().Equal(newer.Id, older.Id);
        ours[0].HasAllLibraries.Should().BeTrue();
        ours[0].LibraryIds.Should().BeEmpty();
    }

    private static Invite NewInvite(Guid createdBy, Guid[]? libraryIds = null, string? note = null, DateTimeOffset? createdAt = null, bool household = false)
    {
        var at = createdAt ?? _created;
        return new Invite(
            Guid.CreateVersion7(), InviteCode.New().Hash, household, household, libraryIds ?? [], household ? 0 : 5, true, note, createdBy, at, at.AddDays(7));
    }
}
