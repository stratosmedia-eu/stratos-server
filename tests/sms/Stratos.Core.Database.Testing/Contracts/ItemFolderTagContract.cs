// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Items;
using Stratos.Core.Items.Queries;
using Stratos.Core.Items.Tags;
using Stratos.Sdk;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior the folder tags (ORG-02) must have on every database provider: tags are replaced as a set, names that differ in
/// case or Unicode form are one tag, the <c>tag</c> filter finds items through the visibility filter (D-13), and a series holds
/// the tags of what lies below it. Each provider's test project derives one class.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class ItemFolderTagContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _added = new(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that replacing tags keeps exactly the new set, and that the root lists the keys.</summary>
    [Fact]
    public async Task ReplaceAsync_NewSet_ReplacesTheOldOne()
    {
        // Arrange
        var store = await GetAsync<IItemFolderTagStore>();
        var library = await SeedLibraryAsync();
        var root = library.Roots[0].Id;
        var item = await SeedItemAsync(library.Id, rootId: root);

        // Act
        await store.ReplaceAsync(item.Id, FolderTag.From(["Korean", "4K"]), Cancel);
        await store.ReplaceAsync(item.Id, FolderTag.From(["Kids", "korean"]), Cancel);
        var keys = await store.ListKeysByRootAsync(root, Cancel);
        await store.ReplaceAsync(item.Id, [], Cancel);
        var after = await store.ListKeysByRootAsync(root, Cancel);

        // Assert
        keys[item.Id].Should().BeEquivalentTo("kids", "korean");
        after.Should().NotContainKey(item.Id);
    }

    /// <summary>Verifies that names equal in case or Unicode form (NFC and NFD) are one tag.</summary>
    [Fact]
    public void From_CaseAndUnicodeForms_AreOneTag()
    {
        // Act
        var tags = FolderTag.From(["Za\u0161to", "ZA\u0160TO", "Zas\u030Cto", " Kids ", ""]);

        // Assert
        tags.Select(tag => tag.Name).Should().Equal("Zašto", "Kids");
    }

    /// <summary>Verifies that the filter finds an item by any spelling of the tag, lists its tags, and leaves out items of libraries the profile may not see.</summary>
    [Fact]
    public async Task QueryAsync_Tag_FindsItemsThroughTheVisibilityFilter()
    {
        // Arrange
        var store = await GetAsync<IItemFolderTagStore>();
        var queries = await GetAsync<IItemBrowseQueries>();
        var account = await SeedAccountAsync(hasAllLibraries: false);
        var visible = await SeedLibraryAsync();
        var hidden = await SeedLibraryAsync();
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(account.Id, [visible.Id], Cancel);
        var film = await SeedItemAsync(visible.Id, rootId: visible.Roots[0].Id);
        var other = await SeedItemAsync(visible.Id, rootId: visible.Roots[0].Id);
        var secret = await SeedItemAsync(hidden.Id, rootId: hidden.Roots[0].Id);
        await store.ReplaceAsync(film.Id, FolderTag.From(["Korean", "Animated"]), Cancel);
        await store.ReplaceAsync(secret.Id, FolderTag.From(["Korean"]), Cancel);
        var profile = account.Profiles[0].Id;

        // Act
        var found = await queries.QueryAsync(new BrowseQuery { ProfileId = profile, Recursive = true, Tag = "KOREAN" }, Cancel);
        var none = await queries.QueryAsync(new BrowseQuery { ProfileId = profile, Recursive = true, Tag = "Japanese" }, Cancel);
        var single = await queries.GetAsync(film.Id, profile, Cancel);
        var untagged = await queries.GetAsync(other.Id, profile, Cancel);

        // Assert
        found.Items.Select(item => item.Id).Should().Equal(film.Id);
        found.Items[0].Tags.Should().Equal("Animated", "Korean");
        none.TotalCount.Should().Be(0);
        single!.Tags.Should().Equal("Animated", "Korean");
        untagged!.Tags.Should().BeEmpty();
    }

    /// <summary>Verifies that a series holds the union of the tags of its episodes, and loses a tag when no episode has it.</summary>
    [Fact]
    public async Task RebuildContainersAsync_SeriesSeasonEpisode_HoldsTheUnionOfWhatLiesBelow()
    {
        // Arrange
        var store = await GetAsync<IItemFolderTagStore>();
        var library = await SeedLibraryAsync();
        var root = library.Roots[0].Id;
        var series = Create(library.Id, ItemKind.Series, "Show", null, null);
        var season = Create(library.Id, ItemKind.Season, "Season 1", series.Id, null);
        var first = Create(library.Id, ItemKind.Episode, "E1", season.Id, root);
        var second = Create(library.Id, ItemKind.Episode, "E2", season.Id, root);
        var repository = await GetAsync<IMediaItemRepository>();
        foreach (var item in new[] { series, season, first, second })
        {
            (await repository.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        }

        await store.ReplaceAsync(first.Id, FolderTag.From(["Animated"]), Cancel);
        await store.ReplaceAsync(second.Id, FolderTag.From(["Kids"]), Cancel);

        // Act
        await store.RebuildContainersAsync(library.Id, Cancel);
        var queries = await GetAsync<IItemBrowseQueries>();
        var account = await SeedAccountAsync();
        var profile = account.Profiles[0].Id;
        var before = (await queries.GetAsync(series.Id, profile, Cancel))!.Tags.ToArray();
        await store.ReplaceAsync(second.Id, [], Cancel);
        await store.RebuildContainersAsync(library.Id, Cancel);
        var after = (await queries.GetAsync(series.Id, profile, Cancel))!.Tags.ToArray();
        var seasonTags = (await queries.GetAsync(season.Id, profile, Cancel))!.Tags.ToArray();

        // Assert
        before.Should().Equal("Animated", "Kids");
        after.Should().Equal("Animated");
        seasonTags.Should().Equal("Animated");
    }

    private static MediaItem Create(Guid libraryId, ItemKind kind, string title, Guid? parentId, Guid? rootId) =>
        MediaItem.Create(Guid.CreateVersion7(), libraryId, kind, title, _added, parentId, rootId: rootId, path: rootId is null ? null : title + ".mkv").Value;
}
