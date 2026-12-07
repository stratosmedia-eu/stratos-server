// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Dapper;
using Stratos.Core.Accounts;
using Stratos.Core.Libraries;
using Stratos.Core.RatingGroups;
using Stratos.Sdk.RatingGroups;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IRatingGroupStore"/> must have on every database provider (PROF-02): groups are kept per
/// account and never cross accounts; a profile is in at most one group; deleting a group or a library cleans up after it.
/// Each provider's test project derives one class from it.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class RatingGroupStoreContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _created = new(2026, 10, 28, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that a group reads back as it was stored: cap, policy, blocked libraries, and no profiles.</summary>
    [Fact]
    public async Task AddAsync_Group_ReadsBackWithItsValues()
    {
        // Arrange
        var store = await GetAsync<IRatingGroupStore>();
        var account = await SeedAccountAsync();
        var (first, second) = (await SeedLibraryAsync(), await SeedLibraryAsync());
        var group = NewGroup(account.Id, "Kids", maxMinAge: 12, UnratedPolicies.Allow, [first.Id, second.Id]);

        // Act
        await store.AddAsync(group, Cancel);
        var read = await store.GetAsync(account.Id, group.Id, Cancel);
        var list = await store.ListAsync(account.Id, Cancel);

        // Assert
        read.Should().NotBeNull();
        read!.Name.Should().Be("Kids");
        read.MaxMinAge.Should().Be(12);
        read.UnratedPolicy.Should().Be(UnratedPolicies.Allow);
        read.BlockedLibraryIds.Should().BeEquivalentTo([first.Id, second.Id]);
        read.ProfileIds.Should().BeEmpty();
        read.CreatedAt.Should().Be(_created);
        list.Select(each => each.Id).Should().Equal(group.Id);
    }

    /// <summary>Verifies that a group with no cap and no blocked library keeps a null cap.</summary>
    [Fact]
    public async Task AddAsync_GroupWithoutCap_KeepsNoCap()
    {
        // Arrange
        var store = await GetAsync<IRatingGroupStore>();
        var account = await SeedAccountAsync();
        var group = NewGroup(account.Id, "Everything", maxMinAge: null, UnratedPolicies.Hide, []);

        // Act
        await store.AddAsync(group, Cancel);
        var read = await store.GetAsync(account.Id, group.Id, Cancel);

        // Assert
        read!.MaxMinAge.Should().BeNull();
        read.UnratedPolicy.Should().Be(UnratedPolicies.Hide);
        read.BlockedLibraryIds.Should().BeEmpty();
    }

    /// <summary>
    /// Verifies that nothing crosses accounts (acceptance of PROF-02): the other account does not see the group, cannot change,
    /// delete, or assign it, and cannot take its profiles out of it; the group is still as it was.
    /// </summary>
    [Fact]
    public async Task AnyCall_OtherAccount_NeverSeesOrChangesTheGroup()
    {
        // Arrange
        var store = await GetAsync<IRatingGroupStore>();
        var owner = await SeedAccountAsync();
        var other = await SeedAccountAsync();
        var group = NewGroup(owner.Id, "Kids", 7, UnratedPolicies.Hide, []);
        await store.AddAsync(group, Cancel);
        (await store.AssignAsync(owner.Id, group.Id, owner.Profiles[0].Id, Cancel)).Should().BeTrue();
        var renamed = NewGroup(other.Id, "Mine now", null, UnratedPolicies.Allow, [], group.Id);

        // Act
        var otherList = await store.ListAsync(other.Id, Cancel);
        var otherGet = await store.GetAsync(other.Id, group.Id, Cancel);
        var updated = await store.UpdateAsync(renamed, Cancel);
        var assigned = await store.AssignAsync(other.Id, group.Id, other.Profiles[0].Id, Cancel);
        var assignedOwnersProfile = await store.AssignAsync(other.Id, group.Id, owner.Profiles[0].Id, Cancel);
        var unassigned = await store.UnassignAsync(other.Id, group.Id, owner.Profiles[0].Id, Cancel);
        var deleted = await store.DeleteAsync(other.Id, group.Id, Cancel);
        var ownerRead = await store.GetAsync(owner.Id, group.Id, Cancel);

        // Assert
        otherList.Should().BeEmpty();
        otherGet.Should().BeNull();
        new[] { updated, assigned, assignedOwnersProfile, unassigned, deleted }.Should().AllBeEquivalentTo(false);
        ownerRead!.Name.Should().Be("Kids");
        ownerRead.MaxMinAge.Should().Be(7);
        ownerRead.ProfileIds.Should().Equal(owner.Profiles[0].Id);
    }

    /// <summary>Verifies that a group of another account cannot be given to a profile, and the profile stays unrestricted.</summary>
    [Fact]
    public async Task AssignAsync_GroupOfAnotherAccount_ChangesNothing()
    {
        // Arrange
        var store = await GetAsync<IRatingGroupStore>();
        var account = await SeedAccountAsync();
        var other = await SeedAccountAsync();
        var foreign = NewGroup(other.Id, "Foreign", 0, UnratedPolicies.Hide, []);
        await store.AddAsync(foreign, Cancel);

        // Act
        var assigned = await store.AssignAsync(account.Id, foreign.Id, account.Profiles[0].Id, Cancel);
        var profile = (await (await GetAsync<IAccountRepository>()).GetByIdAsync(account.Id, Cancel))!.Profiles[0];

        // Assert
        assigned.Should().BeFalse();
        profile.RatingGroupId.Should().BeNull();
    }

    /// <summary>Verifies that a profile is in at most one group: assigning to a second group moves it, and the account's profile reads it.</summary>
    [Fact]
    public async Task AssignAsync_ProfileInAnotherGroup_MovesIt()
    {
        // Arrange
        var store = await GetAsync<IRatingGroupStore>();
        var accounts = await GetAsync<IAccountRepository>();
        var account = await SeedAccountAsync(extraProfiles: 1);
        var (child, parent) = (account.Profiles[1].Id, account.Profiles[0].Id);
        var young = NewGroup(account.Id, "Young", 6, UnratedPolicies.Hide, []);
        var teen = NewGroup(account.Id, "Teen", 14, UnratedPolicies.Allow, [], createdAt: _created.AddMinutes(1));
        await store.AddAsync(young, Cancel);
        await store.AddAsync(teen, Cancel);

        // Act
        var first = await store.AssignAsync(account.Id, young.Id, child, Cancel);
        var second = await store.AssignAsync(account.Id, teen.Id, child, Cancel);
        var groups = await store.ListAsync(account.Id, Cancel);
        var loaded = (await accounts.GetByIdAsync(account.Id, Cancel))!.Profiles;

        // Assert
        (first && second).Should().BeTrue();
        groups.Select(each => each.Name).Should().Equal("Young", "Teen");
        groups[0].ProfileIds.Should().BeEmpty();
        groups[1].ProfileIds.Should().Equal(child);
        loaded.Single(profile => profile.Id == child).RatingGroupId.Should().Be(teen.Id);
        loaded.Single(profile => profile.Id == parent).RatingGroupId.Should().BeNull();
    }

    /// <summary>Verifies that taking a profile out of a group clears it, and that asking for a group it is not in leaves it where it is.</summary>
    [Fact]
    public async Task UnassignAsync_MemberAndNonMember_ClearsOnlyTheMember()
    {
        // Arrange
        var store = await GetAsync<IRatingGroupStore>();
        var account = await SeedAccountAsync();
        var profile = account.Profiles[0].Id;
        var kept = NewGroup(account.Id, "Kept", 12, UnratedPolicies.Hide, []);
        var unrelated = NewGroup(account.Id, "Unrelated", 16, UnratedPolicies.Hide, [], createdAt: _created.AddMinutes(1));
        await store.AddAsync(kept, Cancel);
        await store.AddAsync(unrelated, Cancel);
        await store.AssignAsync(account.Id, kept.Id, profile, Cancel);

        // Act
        var wrongGroup = await store.UnassignAsync(account.Id, unrelated.Id, profile, Cancel);
        var stillIn = (await store.GetAsync(account.Id, kept.Id, Cancel))!.ProfileIds.ToArray();
        var member = await store.UnassignAsync(account.Id, kept.Id, profile, Cancel);
        var again = await store.UnassignAsync(account.Id, kept.Id, profile, Cancel);
        var after = (await store.GetAsync(account.Id, kept.Id, Cancel))!.ProfileIds;

        // Assert
        wrongGroup.Should().BeFalse();
        stillIn.Should().Equal(profile);
        member.Should().BeTrue();
        again.Should().BeFalse();
        after.Should().BeEmpty();
    }

    /// <summary>Verifies that a change replaces the values and the blocked libraries, and keeps the profiles in the group.</summary>
    [Fact]
    public async Task UpdateAsync_ExistingGroup_ReplacesValuesAndKeepsProfiles()
    {
        // Arrange
        var store = await GetAsync<IRatingGroupStore>();
        var account = await SeedAccountAsync();
        var (first, second) = (await SeedLibraryAsync(), await SeedLibraryAsync());
        var group = NewGroup(account.Id, "Kids", 7, UnratedPolicies.Hide, [first.Id]);
        await store.AddAsync(group, Cancel);
        await store.AssignAsync(account.Id, group.Id, account.Profiles[0].Id, Cancel);
        var changed = NewGroup(account.Id, "Teens", null, UnratedPolicies.Allow, [second.Id], group.Id, updatedAt: _created.AddHours(1));

        // Act
        var updated = await store.UpdateAsync(changed, Cancel);
        var read = await store.GetAsync(account.Id, group.Id, Cancel);

        // Assert
        updated.Should().BeTrue();
        read!.Name.Should().Be("Teens");
        read.MaxMinAge.Should().BeNull();
        read.UnratedPolicy.Should().Be(UnratedPolicies.Allow);
        read.BlockedLibraryIds.Should().Equal(second.Id);
        read.ProfileIds.Should().Equal(account.Profiles[0].Id);
        read.UpdatedAt.Should().Be(_created.AddHours(1));
    }

    /// <summary>Verifies that removing a group frees its profiles and takes its blocked-library rows with it, and that a second removal reports nothing to remove.</summary>
    [Fact]
    public async Task DeleteAsync_GroupWithProfiles_LeavesProfilesInNoGroup()
    {
        // Arrange
        var store = await GetAsync<IRatingGroupStore>();
        var accounts = await GetAsync<IAccountRepository>();
        var account = await SeedAccountAsync();
        var library = await SeedLibraryAsync();
        var group = NewGroup(account.Id, "Kids", 7, UnratedPolicies.Hide, [library.Id]);
        await store.AddAsync(group, Cancel);
        await store.AssignAsync(account.Id, group.Id, account.Profiles[0].Id, Cancel);

        // Act
        var first = await store.DeleteAsync(account.Id, group.Id, Cancel);
        var second = await store.DeleteAsync(account.Id, group.Id, Cancel);
        var profile = (await accounts.GetByIdAsync(account.Id, Cancel))!.Profiles[0];
        await using var connection = await OpenConnectionAsync();
        var libraryRows = await connection.ExecuteScalarAsync<long>(new CommandDefinition("SELECT COUNT(*) FROM rating_group_libraries WHERE rating_group_id = @GroupId", new { GroupId = group.Id }, cancellationToken: Cancel));

        // Assert
        first.Should().BeTrue();
        second.Should().BeFalse();
        profile.RatingGroupId.Should().BeNull();
        libraryRows.Should().Be(0);
    }

    /// <summary>Verifies that deleting a library removes it from the groups that blocked it, without removing the group.</summary>
    [Fact]
    public async Task DeleteLibrary_BlockedByGroup_DropsOnlyTheBlock()
    {
        // Arrange
        var store = await GetAsync<IRatingGroupStore>();
        var libraries = await GetAsync<ILibraryRepository>();
        var account = await SeedAccountAsync();
        var (gone, kept) = (await SeedLibraryAsync(), await SeedLibraryAsync());
        var group = NewGroup(account.Id, "Kids", 7, UnratedPolicies.Hide, [gone.Id, kept.Id]);
        await store.AddAsync(group, Cancel);

        // Act
        var deleted = await libraries.DeleteAsync(gone.Id, Cancel);
        var read = await store.GetAsync(account.Id, group.Id, Cancel);

        // Assert
        deleted.Should().BeTrue();
        read!.BlockedLibraryIds.Should().Equal(kept.Id);
    }

    /// <summary>Verifies that deleting the account removes its groups.</summary>
    [Fact]
    public async Task DeleteAccount_WithGroups_RemovesTheGroups()
    {
        // Arrange
        var store = await GetAsync<IRatingGroupStore>();
        var accounts = await GetAsync<IAccountRepository>();
        var account = await SeedAccountAsync();
        var survivor = await SeedAccountAsync();
        await store.AddAsync(NewGroup(account.Id, "Kids", 7, UnratedPolicies.Hide, []), Cancel);
        await store.AddAsync(NewGroup(survivor.Id, "Other", 7, UnratedPolicies.Hide, []), Cancel);

        // Act
        var deleted = await accounts.DeleteAsync(account.Id, Cancel);
        await using var connection = await OpenConnectionAsync();
        var remaining = await connection.ExecuteScalarAsync<long>(new CommandDefinition("SELECT COUNT(*) FROM rating_groups WHERE account_id IN (@Deleted, @Survivor)", new { Deleted = account.Id, Survivor = survivor.Id }, cancellationToken: Cancel));

        // Assert
        deleted.Should().BeTrue();
        remaining.Should().Be(1);
    }

    /// <summary>Verifies that the database itself refuses a profile that points at a group that does not exist, on every provider.</summary>
    [Fact]
    public async Task ProfileRow_PointingAtMissingGroup_IsRefused()
    {
        // Arrange
        var account = await SeedAccountAsync();
        await using var connection = await OpenConnectionAsync();

        // Act
        var act = async () => await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE profiles SET rating_group_id = @GroupId WHERE id = @ProfileId",
            new { GroupId = Guid.CreateVersion7(), ProfileId = account.Profiles[0].Id },
            cancellationToken: Cancel));

        // Assert
        await act.Should().ThrowAsync<DbException>();
    }

    private static RatingGroup NewGroup(
        Guid accountId,
        string name,
        int? maxMinAge,
        string policy,
        Guid[] blockedLibraryIds,
        Guid? id = null,
        DateTimeOffset? createdAt = null,
        DateTimeOffset? updatedAt = null) =>
        RatingGroup.Create(id ?? Guid.CreateVersion7(), accountId, name, maxMinAge, policy, blockedLibraryIds, createdAt ?? _created, updatedAt).Value;
}
