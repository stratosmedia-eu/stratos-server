// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Plugin.Podcasts.Data;
using Stratos.Plugin.Podcasts.Model;
using Stratos.Sdk;

namespace Stratos.Core.Database.Testing.Contracts.Podcasts;

/// <summary>The behavior <see cref="IPodcastStore"/> must have on every database provider (POD-01).</summary>
/// <param name="database">The database of the deriving test class, with the podcast tables.</param>
public abstract class PodcastStoreContract(PodcastTestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _added = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that a podcast's details and refresh state round-trip and it is found by its feed address.</summary>
    [Fact]
    public async Task SaveShowAsync_FullDetails_RoundTripsAndIsFoundByFeed()
    {
        // Arrange
        var store = await database.GetPodcastStoreAsync(Cancel);
        var library = await SeedPodcastLibraryAsync();
        var item = await SeedItemAsync(library.Id, ItemKind.Podcast, "Kava s Ivom");
        var show = new PodcastShow(item.Id, library.Id, new Uri("https://podcast.example.com/kava.xml"))
        {
            Author = "Ivo Ivić",
            Description = "Razgovori.",
            Language = "hr",
            Link = new Uri("https://podcast.example.com/"),
            ImageUrl = new Uri("https://podcast.example.com/cover.jpg"),
            IsExplicit = false,
            ETag = "\"v1\"",
            LastModified = "Tue, 13 Oct 2026 06:00:00 GMT",
            LastRefreshedAt = _added,
            NextRefreshAt = _added.AddHours(1),
            FailureCount = 2,
            LastError = "podcasts.feedUnavailable",
        };

        // Act
        await store.SaveShowAsync(show, Cancel);

        // Assert
        (await store.GetShowAsync(item.Id, Cancel)).Should().Be(show);
        (await store.FindShowAsync(library.Id, new Uri("https://PODCAST.example.com/kava.xml"), Cancel)).Should().Be(item.Id);
        (await store.FindShowAsync(library.Id, new Uri("https://podcast.example.com/other.xml"), Cancel)).Should().BeNull();
    }

    /// <summary>Verifies that only due podcasts are listed, the longest overdue first, up to the limit.</summary>
    [Fact]
    public async Task ListDueAsync_SeveralShows_ReturnsTheDueOnesInOrder()
    {
        // Arrange
        var store = await database.GetPodcastStoreAsync(Cancel);
        var library = await SeedPodcastLibraryAsync();
        var ids = new List<Guid>();
        foreach (var hours in new[] { -1, -3, 2, -2 })
        {
            var item = await SeedItemAsync(library.Id, ItemKind.Podcast, $"Show {hours}");
            await store.SaveShowAsync(new PodcastShow(item.Id, library.Id, new Uri($"https://feeds.example.com/{item.Id}")) { NextRefreshAt = _added.AddHours(hours) }, Cancel);
            ids.Add(item.Id);
        }

        // Act
        var due = await store.ListDueAsync(_added, 2, Cancel);
        var all = await store.ListDueAsync(_added, 10, Cancel);

        // Assert
        due.Select(show => show.ShowId).Should().Equal(ids[1], ids[3]);
        all.Where(show => show.LibraryId == library.Id).Should().HaveCount(3);
    }

    /// <summary>Verifies that an episode round-trips, is found by its feed identifier, and goes with its podcast's item.</summary>
    [Fact]
    public async Task SaveEpisodeAsync_Episode_RoundTripsAndCascades()
    {
        // Arrange
        var store = await database.GetPodcastStoreAsync(Cancel);
        var library = await SeedPodcastLibraryAsync();
        var podcast = await SeedItemAsync(library.Id, ItemKind.Podcast, "Show");
        await store.SaveShowAsync(new PodcastShow(podcast.Id, library.Id, new Uri("https://feeds.example.com/show")) { NextRefreshAt = _added }, Cancel);
        var item = await SeedItemAsync(library.Id, ItemKind.PodcastEpisode, "Episode 1", podcast.Id);
        var episode = new PodcastEpisode(item.Id, library.Id, podcast.Id, "show-1", new Uri("https://cdn.example.com/1.mp3"))
        {
            EnclosureType = "audio/mpeg",
            EnclosureLength = 12_345,
            PublishedAt = _added,
            SeasonNumber = 1,
            EpisodeNumber = 1,
            EpisodeType = EpisodeType.Bonus,
            IsExplicit = true,
            Description = "First.",
            Link = new Uri("https://feeds.example.com/show/1"),
            ImageUrl = new Uri("https://feeds.example.com/show/1.jpg"),
        };

        // Act
        await store.SaveEpisodeAsync(episode, Cancel);
        var stored = await store.GetEpisodeAsync(item.Id, Cancel);
        var ids = await store.GetEpisodeIdsAsync(podcast.Id, Cancel);
        (await (await GetAsync<IMediaItemRepository>()).DeleteAsync(podcast.Id, Cancel)).Should().BeTrue();

        // Assert
        stored.Should().Be(episode);
        ids.Should().Equal(new Dictionary<string, Guid> { ["show-1"] = item.Id });
        (await store.GetEpisodeAsync(item.Id, Cancel)).Should().BeNull();
        (await store.GetShowAsync(podcast.Id, Cancel)).Should().BeNull();
    }

    private async Task<Library> SeedPodcastLibraryAsync()
    {
        var library = TestDataFactory.CreateLibrary(mediaType: MediaType.Podcast);
        (await (await GetAsync<ILibraryRepository>()).AddAsync(library, Cancel)).IsSuccess.Should().BeTrue();
        return library;
    }

    private async Task<MediaItem> SeedItemAsync(Guid libraryId, ItemKind kind, string title, Guid? parentId = null)
    {
        var item = MediaItem.Create(Guid.CreateVersion7(), libraryId, kind, title, _added, parentId).Value;
        (await (await GetAsync<IMediaItemRepository>()).AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        return item;
    }
}
