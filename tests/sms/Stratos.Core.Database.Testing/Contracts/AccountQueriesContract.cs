// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Accounts.Queries;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Paging;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>What every provider's <see cref="IAccountQueries"/> and the server-admin count of <see cref="IAccountRepository"/> must do.</summary>
/// <param name="database">The database of the test class; the tests of one class share it, so they only count what they add.</param>
public abstract class AccountQueriesContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _created = new(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies that an account is read with every public field and its profiles in the order they were created, with
    /// roles from the one role rule, a PIN shown only as a flag, and no hash anywhere in the result.
    /// </summary>
    [Fact]
    public async Task GetByIdAsync_AccountWithProfiles_ReturnsTheReadModelWithoutHashes()
    {
        // Arrange
        var admin = Profile.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "Ana", _created, isAccountAdmin: true, language: "hr").Value;
        var kid = Profile.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "Mia", _created.AddMinutes(1), pinHash: "pin-hash-secret", pinKey: "pin-key-secret", isKid: true).Value;
        var account = Account.Create(
            Guid.CreateVersion7(), $"{Guid.CreateVersion7():N}@example.test", "password-hash-secret", isServerAdmin: true, 0, "HR", [admin, kid], _created, isHousehold: true).Value;
        (await (await GetAsync<IAccountRepository>()).AddAsync(account, Cancel)).IsSuccess.Should().BeTrue();

        // Act
        var dto = await (await GetAsync<IAccountQueries>()).GetByIdAsync(account.Id, Cancel);

        // Assert
        dto.Should().BeEquivalentTo(new AccountDto(
            account.Id,
            account.Email,
            IsServerAdmin: true,
            IsHousehold: true,
            MaxConcurrentStreams: 0,
            HasAllLibraries: false,
            [
                new ProfileDto(admin.Id, account.Id, admin.HouseholdProfileId, "Ana", UserRole.ServerAdmin, HasPin: false, IsKid: false, AvatarUrl: AvatarUrl(admin), Language: "hr"),
                new ProfileDto(kid.Id, account.Id, kid.HouseholdProfileId, "Mia", UserRole.Viewer, HasPin: true, IsKid: true, AvatarUrl: AvatarUrl(kid)),
            ],
            _created,
            "HR",
            LibraryIds: []), options => options.WithStrictOrdering());
        dto!.ToString().Should().NotContain("secret");
    }

    private static string AvatarUrl(Profile profile) => $"/api/v1/avatars/256/{AvatarCatalog.DefaultFor(profile.Id)}.webp";

    /// <summary>Verifies that an unknown identifier gives no account.</summary>
    [Fact]
    public async Task GetByIdAsync_UnknownId_ReturnsNull() =>
        (await (await GetAsync<IAccountQueries>()).GetByIdAsync(Guid.CreateVersion7(), Cancel)).Should().BeNull();

    /// <summary>
    /// Verifies the list: ordered by e-mail address, every account with its own profiles only, a total that counts
    /// all accounts, and pages that do not overlap.
    /// </summary>
    [Fact]
    public async Task ListAsync_SeveralAccounts_PagesThemInEmailOrderWithTheirOwnProfiles()
    {
        // Arrange
        var queries = await GetAsync<IAccountQueries>();
        var seeded = new[] { await SeedAccountAsync(extraProfiles: 2), await SeedAccountAsync(), await SeedAccountAsync(extraProfiles: 1) };

        // Act
        var all = await queries.ListAsync(new PageRequest(1, PageRequest.MaxPageSize), Cancel);
        var first = await queries.ListAsync(new PageRequest(1, 2), Cancel);
        var second = await queries.ListAsync(new PageRequest(2, 2), Cancel);

        // Assert
        all.TotalItems.Should().BeGreaterThanOrEqualTo(3);
        all.Items.Select(account => account.Email).Should().BeInAscendingOrder(StringComparer.Ordinal);
        foreach (var account in seeded)
        {
            var listed = all.Items.Single(each => each.Id == account.Id);
            listed.Profiles.Select(profile => profile.Id).Should().BeEquivalentTo(account.Profiles.Select(profile => profile.Id));
            listed.Profiles.Should().AllSatisfy(profile => profile.AccountId.Should().Be(account.Id));
        }

        first.TotalItems.Should().Be(all.TotalItems);
        first.Items.Should().HaveCount(2);
        second.Items.Should().NotBeEmpty();
        first.Items.Concat(second.Items).Select(account => account.Id).Should().Equal(all.Items.Take(first.Items.Count + second.Items.Count).Select(account => account.Id));
    }

    /// <summary>Verifies that a page request out of range is a programming error, as in the other query services.</summary>
    [Fact]
    public async Task ListAsync_PageOutOfRange_Throws()
    {
        // Arrange
        var queries = await GetAsync<IAccountQueries>();

        // Act
        var act = () => queries.ListAsync(new PageRequest(0, 20), Cancel);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    /// <summary>Verifies that only accounts that manage the server are counted as server admins.</summary>
    [Fact]
    public async Task CountServerAdminsAsync_AdminAndOrdinaryAccountAdded_CountsOnlyTheAdmin()
    {
        // Arrange
        var repository = await GetAsync<IAccountRepository>();
        var before = await repository.CountServerAdminsAsync(Cancel);
        var admin = Account.Create(
            Guid.CreateVersion7(), $"{Guid.CreateVersion7():N}@example.test", "password-hash", isServerAdmin: true, 5, null, [TestDataFactory.CreateProfile(isAccountAdmin: true)], _created).Value;
        (await repository.AddAsync(admin, Cancel)).IsSuccess.Should().BeTrue();
        await SeedAccountAsync();

        // Act
        var after = await repository.CountServerAdminsAsync(Cancel);
        await repository.DeleteAsync(admin.Id, Cancel);
        var afterDelete = await repository.CountServerAdminsAsync(Cancel);

        // Assert
        after.Should().Be(before + 1);
        afterDelete.Should().Be(before);
    }
}
