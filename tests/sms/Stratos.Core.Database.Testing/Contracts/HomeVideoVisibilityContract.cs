// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Access;
using Stratos.Core.Accounts;
using Stratos.Core.Invites;
using Stratos.Core.Items;
using Stratos.Core.Items.Queries;
using Stratos.Core.Libraries;
using Stratos.Core.Libraries.Queries;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Paging;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The visibility filter for home-video libraries on every provider (HOMEVID-01, D-13): private to the owning account
/// until it shares the library with chosen accounts. Each test checks every read path: the item queries, the library
/// list, the home-video query, and <see cref="IContentAccessPolicy"/>.
/// </summary>
/// <param name="database">The database of the test class.</param>
public abstract class HomeVideoVisibilityContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies that only the owning account's profiles see a home-video library: not another account that sees "all
    /// libraries" (a household), not a guest the server admin gave the library to, not a server admin account.
    /// </summary>
    [Fact]
    public async Task Private_OwnerAndOthers_OnlyTheOwnerSeesIt()
    {
        // Arrange
        var owner = await SeedAccountAsync(extraProfiles: 1, hasAllLibraries: true);
        var household = await SeedAccountAsync(hasAllLibraries: true);
        var granted = await SeedAccountAsync(hasAllLibraries: false);
        var admin = await SeedAdminAsync();
        var (library, video) = await SeedHomeVideosAsync(owner.Id);
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(granted.Id, [library.Id], Cancel);

        // Act and assert
        foreach (var profile in owner.Profiles)
        {
            await ShouldSeeAsync(profile.Id, library, video, true);
        }

        await ShouldSeeAsync(household.Profiles[0].Id, library, video, false);
        await ShouldSeeAsync(granted.Profiles[0].Id, library, video, false);
        await ShouldSeeAsync(admin.Profiles[0].Id, library, video, false);
    }

    /// <summary>Verifies that an invited household and an invited guest whose invite lists the library see nothing of it.</summary>
    [Fact]
    public async Task Invites_HouseholdOrListingIt_SeeNothing()
    {
        // Arrange
        var owner = await SeedAccountAsync(hasAllLibraries: true);
        var (library, video) = await SeedHomeVideosAsync(owner.Id);
        var invites = await GetAsync<IInviteStore>();
        var at = _now;
        var householdInvite = new Invite(Guid.CreateVersion7(), InviteCode.New().Hash, true, true, [], 0, true, null, owner.Id, at, at.AddDays(7));
        var guestInvite = new Invite(Guid.CreateVersion7(), InviteCode.New().Hash, false, false, [library.Id], 5, true, null, owner.Id, at, at.AddDays(7));
        await invites.AddAsync(householdInvite, Cancel);
        await invites.AddAsync(guestInvite, Cancel);
        var household = TestDataFactory.CreateAccount(hasAllLibraries: true);
        var guest = TestDataFactory.CreateAccount(hasAllLibraries: false);

        // Act
        (await invites.RedeemAsync(householdInvite.Id, household, at.AddMinutes(1), Cancel)).IsSuccess.Should().BeTrue();
        (await invites.RedeemAsync(guestInvite.Id, guest, at.AddMinutes(1), Cancel)).IsSuccess.Should().BeTrue();

        // Assert
        await ShouldSeeAsync(household.Profiles[0].Id, library, video, false);
        await ShouldSeeAsync(guest.Profiles[0].Id, library, video, false);
    }

    /// <summary>Verifies that sharing shows the library to exactly the chosen accounts, and taking the share back hides it again.</summary>
    [Fact]
    public async Task Shared_ChosenAccountsOnly_AndRevocable()
    {
        // Arrange
        var owner = await SeedAccountAsync(hasAllLibraries: true);
        var grandparents = await SeedAccountAsync(extraProfiles: 1, hasAllLibraries: false);
        var neighbours = await SeedAccountAsync(hasAllLibraries: true);
        var (library, video) = await SeedHomeVideosAsync(owner.Id);
        var shares = await GetAsync<ILibraryShareStore>();

        // Act and assert
        await shares.ReplaceAsync(library.Id, [grandparents.Id], Cancel);
        (await shares.GetAccountIdsAsync(library.Id, Cancel)).Should().Equal(grandparents.Id);
        foreach (var profile in grandparents.Profiles)
        {
            await ShouldSeeAsync(profile.Id, library, video, true);
        }

        await ShouldSeeAsync(neighbours.Profiles[0].Id, library, video, false);
        await ShouldSeeAsync(owner.Profiles[0].Id, library, video, true);

        await shares.ReplaceAsync(library.Id, [], Cancel);
        await ShouldSeeAsync(grandparents.Profiles[0].Id, library, video, false);
        await ShouldSeeAsync(owner.Profiles[0].Id, library, video, true);
    }

    /// <summary>Verifies that other libraries keep the old rule next to a private one (household sees all, guest sees its grants).</summary>
    [Fact]
    public async Task OtherLibraries_HomeVideosSeeded_RulesUnchanged()
    {
        // Arrange
        var owner = await SeedAccountAsync(hasAllLibraries: true);
        var household = await SeedAccountAsync(hasAllLibraries: true);
        var guest = await SeedAccountAsync(hasAllLibraries: false);
        var films = await SeedLibraryAsync();
        var film = await SeedItemAsync(films.Id, films.Roots[0].Id);
        await SeedHomeVideosAsync(owner.Id);
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(guest.Id, [films.Id], Cancel);
        var policy = await GetAsync<IContentAccessPolicy>();

        // Act and assert
        (await policy.CanSeeItemAsync(household.Profiles[0].Id, film.Id, Cancel)).Should().BeTrue();
        (await policy.CanSeeItemAsync(guest.Profiles[0].Id, film.Id, Cancel)).Should().BeTrue();
        (await policy.CanSeeLibraryAsync(owner.Profiles[0].Id, films.Id, Cancel)).Should().BeTrue();
    }

    /// <summary>Verifies that the home-video query groups by folder in recording order, and deleting the owner deletes the library.</summary>
    [Fact]
    public async Task HomeVideoQuery_GroupsByFolder_AndGoesWithTheOwner()
    {
        // Arrange
        var owner = await SeedAccountAsync(hasAllLibraries: true);
        var (library, folderItem) = await SeedHomeVideosAsync(owner.Id);
        var queries = await GetAsync<IHomeVideoQueries>();

        // Act
        var folders = await queries.ListAsync(owner.Profiles[0].Id, library.Id, Cancel);
        await (await GetAsync<IAccountRepository>()).DeleteAsync(owner.Id, Cancel);

        // Assert
        var folder = folders.Should().ContainSingle().Subject;
        folder.Title.Should().Be("2024 Ljeto");
        folder.FolderId.Should().Be(folderItem.Id);
        folder.Videos.Should().ContainSingle().Which.Title.Should().Be("VID_0001");
        (await (await GetAsync<ILibraryRepository>()).GetByIdAsync(library.Id, Cancel)).Should().BeNull();
    }

    private async Task<Account> SeedAdminAsync()
    {
        var plain = TestDataFactory.CreateAccount(hasAllLibraries: true);
        var admin = Account.Create(plain.Id, plain.Email, plain.PasswordHash, isServerAdmin: true, 2, null, plain.Profiles, plain.CreatedAt, hasAllLibraries: true).Value;
        (await (await GetAsync<IAccountRepository>()).AddAsync(admin, Cancel)).IsSuccess.Should().BeTrue();
        return admin;
    }

    private async Task<(Library Library, MediaItem Folder)> SeedHomeVideosAsync(Guid ownerAccountId)
    {
        var root = TestDataFactory.CreateLibraryRoot();
        var library = Library.Create(
            Guid.CreateVersion7(), $"Kućni videi {Guid.CreateVersion7():N}", MediaType.Video, [root], "video", _now,
            content: LibraryContent.HomeVideos, ownerAccountId: ownerAccountId).Value;
        (await (await GetAsync<ILibraryRepository>()).AddAsync(library, Cancel)).IsSuccess.Should().BeTrue();
        var items = await GetAsync<IMediaItemRepository>();
        var folder = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.HomeVideoFolder, "2024 Ljeto", _now).Value;
        var video = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.HomeVideo, "VID_0001", _now, folder.Id, rootId: root.Id, path: "2024 Ljeto/VID_0001.mp4").Value;
        (await items.AddAsync(folder, Cancel)).IsSuccess.Should().BeTrue();
        (await items.AddAsync(video, Cancel)).IsSuccess.Should().BeTrue();
        return (library, folder);
    }

    // The library's top-level item is the folder; its child is the video. Every read path must agree.
    private async Task ShouldSeeAsync(Guid profileId, Library library, MediaItem folder, bool expected)
    {
        var queries = await GetAsync<IMediaItemQueries>();
        var policy = await GetAsync<IContentAccessPolicy>();
        var list = await queries.ListByLibraryAsync(library.Id, profileId, new PageRequest(1, 50), Cancel);
        var children = await queries.ListChildrenAsync(folder.Id, profileId, Cancel);
        var detail = await queries.GetDetailAsync(folder.Id, profileId, Cancel);
        var visibleLibraries = await (await GetAsync<ILibraryQueries>()).ListVisibleAsync(profileId, Cancel);
        var homeVideos = await (await GetAsync<IHomeVideoQueries>()).ListAsync(profileId, null, Cancel);

        list.Items.Any(each => each.Id == folder.Id).Should().Be(expected, "the library list");
        children.Count.Should().Be(expected ? 1 : 0, "the folder's videos");
        (detail is not null).Should().Be(expected, "the detail");
        visibleLibraries.Any(each => each.Id == library.Id).Should().Be(expected, "the visible libraries");
        homeVideos.Any(each => each.LibraryId == library.Id).Should().Be(expected, "the home videos");
        (await policy.CanSeeItemAsync(profileId, folder.Id, Cancel)).Should().Be(expected, "the policy, item");
        (await policy.CanSeeLibraryAsync(profileId, library.Id, Cancel)).Should().Be(expected, "the policy, library");
        foreach (var child in children)
        {
            (await policy.CanSeeItemAsync(profileId, child.Id, Cancel)).Should().Be(expected);
        }
    }
}
