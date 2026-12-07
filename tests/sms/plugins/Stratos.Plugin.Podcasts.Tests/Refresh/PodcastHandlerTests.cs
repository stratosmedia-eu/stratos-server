// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Stratos.Plugin.Podcasts.Data;
using Microsoft.Extensions.Options;
using NSubstitute;
using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Plugin.Podcasts.Feeds;
using Stratos.Plugin.Podcasts.Refresh;
using Stratos.Plugin.Podcasts.Tests.Feeds;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Podcasts.Tests.Refresh;

/// <summary>Tests for <see cref="AddPodcastHandler"/>, <see cref="RefreshPodcastHandler"/>, and the refresh worker's round.</summary>
public sealed class PodcastHandlerTests : IDisposable
{
    private static readonly DateTimeOffset _start = new(2026, 10, 17, 8, 0, 0, TimeSpan.Zero);
    private readonly ManualClock _time = new(_start);
    private readonly InMemoryPodcastStore _store = new();
    private readonly Dictionary<Guid, MediaItem> _items = [];
    private readonly IMediaItemRepository _itemRepository = Substitute.For<IMediaItemRepository>();
    private readonly ILibraryRepository _libraries = Substitute.For<ILibraryRepository>();
    private readonly IEventPublisher _events = Substitute.For<IEventPublisher>();
    private readonly FakeFeedServer _server = new();
    private readonly PodcastOptions _options = new();

    /// <summary>Initializes a new instance of the <see cref="PodcastHandlerTests"/> class with items kept in memory.</summary>
    public PodcastHandlerTests()
    {
        _itemRepository.AddAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(call => Keep(call.Arg<MediaItem>()));
        _itemRepository.UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(call => Keep(call.Arg<MediaItem>()));
        _itemRepository.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(call => _items.GetValueOrDefault(call.Arg<Guid>()));
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose() => _server.Dispose();

    /// <summary>Verifies that adding a feed creates the podcast and its playable episodes as items, and schedules the next refresh.</summary>
    [Fact]
    public async Task AddAsync_Feed_CreatesPodcastAndEpisodes()
    {
        // Arrange
        var library = PodcastLibrary();
        _server.ThenFeed(FeedDocuments.Rss, "\"v1\"");

        // Act
        var added = await Add().AddAsync(library.Id, "https://podcast.example.com/kava.xml", Cancel);

        // Assert
        added.IsSuccess.Should().BeTrue();
        var podcast = _items[added.Value];
        podcast.Kind.Should().Be(ItemKind.Podcast);
        podcast.Title.Should().Be("Kava s Ivom");
        var episodes = _items.Values.Where(item => item.Kind == ItemKind.PodcastEpisode).ToArray();
        episodes.Should().HaveCount(2).And.OnlyContain(item => item.ParentId == podcast.Id && item.RootId == null && item.Path == null);
        episodes.Single(item => item.Title == "Epizoda 2: Jutro").DurationMs.Should().Be(3_723_000);
        var show = (await _store.GetShowAsync(podcast.Id, Cancel)).Should().BeOfType<Model.PodcastShow>().Subject;
        show.ETag.Should().Be("\"v1\"");
        show.Author.Should().Be("Ivo Ivić");
        show.NextRefreshAt.Should().Be(_start + TimeSpan.FromHours(2), "the feed's ttl of 120 minutes is longer than the interval");
        await _events.Received(3).PublishAsync(Arg.Any<ItemAdded>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies what is refused before anything is stored.</summary>
    /// <param name="scenario">What is wrong.</param>
    /// <param name="code">The expected error code.</param>
    [Theory]
    [InlineData("badUrl", "podcasts.feedUrlInvalid")]
    [InlineData("musicLibrary", "podcasts.notAPodcastLibrary")]
    [InlineData("notAFeed", "podcasts.feedInvalid")]
    [InlineData("duplicate", "podcasts.feedExists")]
    public async Task AddAsync_Refused_StoresNothing(string scenario, string code)
    {
        // Arrange
        var library = PodcastLibrary(scenario == "musicLibrary" ? MediaType.Music : MediaType.Podcast);
        if (scenario == "duplicate")
        {
            _server.ThenFeed(FeedDocuments.Atom);
            (await Add().AddAsync(library.Id, "https://atom.example.com/feed", Cancel)).IsSuccess.Should().BeTrue();
        }

        _server.ThenFeed("<html><body>Not a feed</body></html>");
        var count = _items.Count;

        // Act
        var added = await Add().AddAsync(library.Id, scenario == "badUrl" ? "javascript:alert(1)" : "https://atom.example.com/feed", Cancel);

        // Assert
        added.Error.Code.Should().Be(code);
        _items.Should().HaveCount(count);
    }

    /// <summary>Verifies that a refresh sends the validators, a 304 changes nothing, and a later feed adds only the new episode.</summary>
    [Fact]
    public async Task RefreshAsync_NotModifiedThenNewEpisode_AddsOnlyTheNewOne()
    {
        // Arrange
        var library = PodcastLibrary();
        _server.ThenFeed(FeedDocuments.Atom, "\"v1\"");
        var podcastId = (await Add().AddAsync(library.Id, "https://atom.example.com/feed", Cancel)).Value;
        var second = FeedDocuments.Atom.Replace("<entry>", """
            <entry>
              <id>urn:uuid:7f0e8a10-0000-4000-8000-000000000002</id>
              <title>Second</title>
              <link rel="enclosure" href="https://atom.example.com/2.m4a" type="audio/mp4"/>
            </entry>
            <entry>
            """, StringComparison.Ordinal);
        _server.ThenStatus(HttpStatusCode.NotModified).ThenFeed(second, "\"v2\"");

        // Act
        var unchanged = await Refresh().RefreshAsync(podcastId, Cancel);
        var changed = await Refresh().RefreshAsync(podcastId, Cancel);

        // Assert
        unchanged.Value.NotModified.Should().BeTrue();
        changed.Value.Should().Be(new RefreshSummary(false, Added: 1, Updated: 1));
        _server.Requests[1].Headers.GetValues("If-None-Match").Should().Equal("\"v1\"");
        _store.Episodes.Should().HaveCount(2);
        (await _store.GetShowAsync(podcastId, Cancel)).Should().BeOfType<Model.PodcastShow>().Which.ETag.Should().Be("\"v2\"");
    }

    /// <summary>Verifies that failed refreshes are recorded and each waits twice as long as the one before, up to the longest wait.</summary>
    [Fact]
    public async Task RefreshAsync_Failures_BackOff()
    {
        // Arrange
        var library = PodcastLibrary();
        _server.ThenFeed(FeedDocuments.Atom);
        var podcastId = (await Add().AddAsync(library.Id, "https://atom.example.com/feed", Cancel)).Value;
        var waits = new List<TimeSpan>();

        // Act
        for (var attempt = 0; attempt < 7; attempt++)
        {
            _server.ThenStatus(HttpStatusCode.ServiceUnavailable);
            (await Refresh().RefreshAsync(podcastId, Cancel)).Error.Code.Should().Be("podcasts.feedUnavailable");
            waits.Add(((await _store.GetShowAsync(podcastId, Cancel))?.NextRefreshAt ?? DateTimeOffset.MinValue) - _time.GetUtcNow());
        }

        // Assert
        waits.Select(wait => wait.TotalHours).Should().Equal(1, 2, 4, 8, 16, 24, 24);
        var show = (await _store.GetShowAsync(podcastId, Cancel)).Should().BeOfType<Model.PodcastShow>().Subject;
        show.FailureCount.Should().Be(7);
        show.LastError.Should().Be("podcasts.feedUnavailable");
    }

    /// <summary>Verifies that the worker's round refreshes only the feeds that are due.</summary>
    [Fact]
    public async Task RunOnceAsync_DueFeeds_AreRefreshed()
    {
        // Arrange
        var library = PodcastLibrary();
        _server.ThenFeed(FeedDocuments.Atom);
        await Add().AddAsync(library.Id, "https://atom.example.com/feed", Cancel);
        await using var services = new ServiceCollection()
            .AddSingleton<IPodcastStore>(_store)
            .AddScoped(_ => Refresh())
            .BuildServiceProvider();
        var worker = new PodcastRefreshWorker(services.GetRequiredService<IServiceScopeFactory>(), _time, Options.Create(_options), NullLogger<PodcastRefreshWorker>.Instance);

        // Act
        var early = await worker.RunOnceAsync(Cancel);
        _time.Advance(TimeSpan.FromHours(1));
        _server.ThenStatus(HttpStatusCode.NotModified);
        var due = await worker.RunOnceAsync(Cancel);

        // Assert
        early.Should().Be(0);
        due.Should().Be(1);
        _server.Requests.Should().HaveCount(2);
    }

    private Library PodcastLibrary(MediaType mediaType = MediaType.Podcast)
    {
        var library = Library.Create(Guid.CreateVersion7(), "Podcasti", mediaType, [LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Local, "/media/podcasts").Value], "podcasts", _start).Value;
        _libraries.GetByIdAsync(library.Id, Arg.Any<CancellationToken>()).Returns(library);
        return library;
    }

    private Task<Result> Keep(MediaItem item)
    {
        _items[item.Id] = item;
        return Task.FromResult(Result.Success());
    }

    private RefreshPodcastHandler Refresh() => new(
        _store,
        _itemRepository,
        new PodcastFeedClient(_server, Options.Create(_options), NullLogger<PodcastFeedClient>.Instance),
        new SequentialIds(),
        _events,
        _time,
        Options.Create(_options));

    private AddPodcastHandler Add() => new(
        _libraries,
        _itemRepository,
        _store,
        new PodcastFeedClient(_server, Options.Create(_options), NullLogger<PodcastFeedClient>.Instance),
        Refresh(),
        new SequentialIds(),
        _events,
        _time,
        Options.Create(_options));

    private sealed class SequentialIds : IIdGenerator
    {
        public Guid NewId() => Guid.CreateVersion7();
    }

    private sealed class ManualClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
