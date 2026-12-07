// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Access;
using Stratos.Core.Accounts;
using Stratos.Core.Items.Queries;
using Stratos.Sdk.Paging;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The visibility filter on every provider (AUTH-05.2 and 05.3, DECISIONS.md D-13): one test per rule, through the item
/// queries and through <see cref="IContentAccessPolicy"/>, which must agree.
/// </summary>
/// <param name="database">The database of the test class.</param>
public abstract class VisibilityContract(TestDatabase database) : RepositoryContract(database)
{
    /// <summary>Verifies that an account that sees every library sees items of every library, also one created after its access was set.</summary>
    [Fact]
    public async Task AllLibraries_TwoLibraries_SeesBoth()
    {
        // Arrange
        var account = await SeedAccountAsync(hasAllLibraries: true);
        var (first, firstItem) = await SeedLibraryWithItemAsync();
        var (second, secondItem) = await SeedLibraryWithItemAsync();
        var profile = account.Profiles[0].Id;

        // Act and assert
        await ShouldSeeAsync(profile, first, firstItem, true);
        await ShouldSeeAsync(profile, second, secondItem, true);
    }

    /// <summary>
    /// Verifies the hard boundary for a guest account (D-13): it sees the library it was given, with the item's detail and
    /// children, and nothing of a library it was not given, in any query.
    /// </summary>
    [Fact]
    public async Task ChosenLibraries_GivenOneOfTwo_SeesOnlyThatOne()
    {
        // Arrange
        var account = await SeedAccountAsync(extraProfiles: 1, hasAllLibraries: false);
        var (given, givenItem) = await SeedLibraryWithItemAsync();
        var (other, otherItem) = await SeedLibraryWithItemAsync();
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(account.Id, [given.Id], Cancel);

        // Act and assert: every profile of the account follows the account's access.
        foreach (var profile in account.Profiles)
        {
            await ShouldSeeAsync(profile.Id, given, givenItem, true);
            await ShouldSeeAsync(profile.Id, other, otherItem, false);
        }
    }

    /// <summary>Verifies that a guest account without chosen libraries sees nothing, and that taking a library away hides it again.</summary>
    [Fact]
    public async Task ChosenLibraries_NoneOrTakenAway_SeesNothing()
    {
        // Arrange
        var account = await SeedAccountAsync(hasAllLibraries: false);
        var (library, item) = await SeedLibraryWithItemAsync();
        var store = await GetAsync<ILibraryAccessStore>();
        var profile = account.Profiles[0].Id;

        // Act and assert
        await ShouldSeeAsync(profile, library, item, false);
        await store.ReplaceAsync(account.Id, [library.Id], Cancel);
        await ShouldSeeAsync(profile, library, item, true);
        await store.ReplaceAsync(account.Id, [], Cancel);
        await ShouldSeeAsync(profile, library, item, false);
        (await store.GetLibraryIdsAsync(account.Id, Cancel)).Should().BeEmpty();
    }

    /// <summary>Verifies that one account's access never leaks to another account's profiles.</summary>
    [Fact]
    public async Task ChosenLibraries_OtherAccountGiven_DoesNotLeak()
    {
        // Arrange
        var owner = await SeedAccountAsync(hasAllLibraries: false);
        var neighbour = await SeedAccountAsync(hasAllLibraries: false);
        var (library, item) = await SeedLibraryWithItemAsync();
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(owner.Id, [library.Id], Cancel);

        // Act and assert
        await ShouldSeeAsync(owner.Profiles[0].Id, library, item, true);
        await ShouldSeeAsync(neighbour.Profiles[0].Id, library, item, false);
    }

    /// <summary>Verifies that a profile that does not exist sees nothing, and that an item or library that does not exist is not "seen".</summary>
    [Fact]
    public async Task UnknownProfileOrItem_UnknownIds_IsNeverSeen()
    {
        // Arrange
        var account = await SeedAccountAsync(hasAllLibraries: true);
        var (library, item) = await SeedLibraryWithItemAsync();
        var policy = await GetAsync<IContentAccessPolicy>();

        // Act and assert
        await ShouldSeeAsync(Guid.CreateVersion7(), library, item, false);
        (await policy.CanSeeItemAsync(account.Profiles[0].Id, Guid.CreateVersion7(), Cancel)).Should().BeFalse();
        (await policy.CanSeeLibraryAsync(account.Profiles[0].Id, Guid.CreateVersion7(), Cancel)).Should().BeFalse();
    }

    private async Task<(Libraries.Library Library, Items.MediaItem Item)> SeedLibraryWithItemAsync()
    {
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id, library.Roots[0].Id);
        await SeedItemAsync(library.Id, library.Roots[0].Id, parentId: item.Id);
        return (library, item);
    }

    private async Task ShouldSeeAsync(Guid profileId, Libraries.Library library, Items.MediaItem item, bool expected)
    {
        var queries = await GetAsync<IMediaItemQueries>();
        var policy = await GetAsync<IContentAccessPolicy>();
        var list = await queries.ListByLibraryAsync(library.Id, profileId, new PageRequest(1, 50), Cancel);
        var children = await queries.ListChildrenAsync(item.Id, profileId, Cancel);
        var detail = await queries.GetDetailAsync(item.Id, profileId, Cancel);

        list.Items.Any(each => each.Id == item.Id).Should().Be(expected, "the library list of {0}", library.Name);
        children.Count.Should().Be(expected ? 1 : 0);
        (detail is not null).Should().Be(expected);
        (await policy.CanSeeItemAsync(profileId, item.Id, Cancel)).Should().Be(expected);
        (await policy.CanSeeLibraryAsync(profileId, library.Id, Cancel)).Should().Be(expected);
    }
}
