// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Core.Items;
using Stratos.Core.Results;
using Stratos.Plugin.Podcasts.Data;
using Stratos.Plugin.Podcasts.Feeds;
using Stratos.Plugin.Podcasts.Model;
using Stratos.Sdk;

namespace Stratos.Plugin.Podcasts.Refresh;

/// <summary>
/// Refreshes one podcast: fetches its feed with a conditional request, stores the show and every episode the feed lists
/// (new ones become items), and schedules the next refresh. Episodes the feed no longer lists are kept: feeds drop old
/// episodes, and what is kept is a retention rule (POD-02), not the feed's.
/// </summary>
/// <param name="store">The podcast tables.</param>
/// <param name="items">The server's items.</param>
/// <param name="client">Fetches feeds through the address guard.</param>
/// <param name="ids">Makes item IDs.</param>
/// <param name="events">Tells the rest of the server about new and changed items.</param>
/// <param name="time">The clock.</param>
/// <param name="options">The plugin's settings.</param>
internal sealed class RefreshPodcastHandler(
    IPodcastStore store,
    IMediaItemRepository items,
    PodcastFeedClient client,
    IIdGenerator ids,
    IEventPublisher events,
    TimeProvider time,
    IOptions<PodcastOptions> options)
{
    /// <summary>Refreshes a podcast.</summary>
    /// <param name="showId">The podcast's item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// What changed; <see cref="PodcastErrors.PodcastNotFound"/>; or why the feed could not be fetched or read (the
    /// failure is recorded and the next attempt waits longer).
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<RefreshSummary>> RefreshAsync(Guid showId, CancellationToken cancellationToken = default)
    {
        var show = await store.GetShowAsync(showId, cancellationToken).ConfigureAwait(false);
        var item = show is null ? null : await items.GetByIdAsync(showId, cancellationToken).ConfigureAwait(false);
        if (show is null || item is null)
        {
            return PodcastErrors.PodcastNotFound;
        }

        var fetched = await client.FetchAsync(show.FeedUrl, show.ETag, show.LastModified, cancellationToken).ConfigureAwait(false);
        if (fetched.IsFailure)
        {
            return await FailAsync(show, fetched.Error, cancellationToken).ConfigureAwait(false);
        }

        var now = time.GetUtcNow();
        if (fetched.Value.NotModified)
        {
            await store.SaveShowAsync(Succeeded(show, fetched.Value, now, timeToLive: null), cancellationToken).ConfigureAwait(false);
            return new RefreshSummary(NotModified: true, 0, 0);
        }

        var feed = PodcastFeedParser.Parse(fetched.Value.Document, options.Value.MaxFeedBytes, options.Value.MaxEpisodes);
        if (feed.IsFailure)
        {
            return await FailAsync(show, feed.Error, cancellationToken).ConfigureAwait(false);
        }

        return await ApplyAsync(show, item, fetched.Value, feed.Value, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Stores what a fetched feed says: the show's details, its episodes, and the next refresh.</summary>
    /// <param name="show">The podcast as stored.</param>
    /// <param name="item">The podcast's item.</param>
    /// <param name="fetch">The answer the feed came in, for its validators.</param>
    /// <param name="feed">The feed.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>What changed, or the error of an item that could not be stored.</returns>
    internal async Task<Result<RefreshSummary>> ApplyAsync(PodcastShow show, MediaItem item, FeedFetch fetch, ParsedFeed feed, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        if (!string.Equals(item.Title, feed.Title, StringComparison.Ordinal))
        {
            var renamed = MediaItem.Create(item.Id, item.LibraryId, item.Kind, feed.Title, item.DateAdded, item.ParentId, dateModified: now);
            var updated = renamed.IsSuccess ? await items.UpdateAsync(renamed.Value, cancellationToken).ConfigureAwait(false) : Result.Failure(renamed.Error);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            await events.PublishAsync(new ItemUpdated(item.Id, item.LibraryId, item.Kind, now), cancellationToken).ConfigureAwait(false);
        }

        var known = await store.GetEpisodeIdsAsync(show.ShowId, cancellationToken).ConfigureAwait(false);
        var added = 0;
        var refreshed = 0;
        foreach (var parsed in feed.Episodes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var isNew = !known.TryGetValue(parsed.FeedGuid, out var episodeId);
            var episode = isNew
                ? MediaItem.Create(ids.NewId(), show.LibraryId, ItemKind.PodcastEpisode, parsed.Title, now, show.ShowId, year: parsed.PublishedAt?.Year, durationMs: parsed.DurationMs, indexNumber: parsed.EpisodeNumber)
                : await ExistingAsync(episodeId, parsed, now, cancellationToken).ConfigureAwait(false);
            if (episode.IsFailure)
            {
                return episode.Error;
            }

            var saved = isNew
                ? await items.AddAsync(episode.Value, cancellationToken).ConfigureAwait(false)
                : await items.UpdateAsync(episode.Value, cancellationToken).ConfigureAwait(false);
            if (saved.IsFailure)
            {
                return saved.Error;
            }

            await store.SaveEpisodeAsync(ToEpisode(episode.Value.Id, show, parsed), cancellationToken).ConfigureAwait(false);
            if (isNew)
            {
                added++;
                await events.PublishAsync(new ItemAdded(episode.Value.Id, show.LibraryId, ItemKind.PodcastEpisode, now), cancellationToken).ConfigureAwait(false);
            }
            else
            {
                refreshed++;
            }
        }

        await store.SaveShowAsync(Succeeded(show, fetch, now, feed.TimeToLive) with
        {
            Author = feed.Author,
            Description = feed.Description,
            Language = feed.Language,
            Link = feed.Link,
            ImageUrl = feed.ImageUrl,
            IsExplicit = feed.IsExplicit,
        }, cancellationToken).ConfigureAwait(false);
        return new RefreshSummary(NotModified: false, added, refreshed);
    }

    private async Task<Result<MediaItem>> ExistingAsync(Guid episodeId, ParsedEpisode parsed, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // The item was there when the IDs were read; a concurrent delete makes this episode new again next time.
        var current = await items.GetByIdAsync(episodeId, cancellationToken).ConfigureAwait(false);
        return current is null
            ? Result.Failure<MediaItem>(PodcastErrors.PodcastNotFound)
            : MediaItem.Create(
                current.Id,
                current.LibraryId,
                current.Kind,
                parsed.Title,
                current.DateAdded,
                current.ParentId,
                year: parsed.PublishedAt?.Year,
                durationMs: parsed.DurationMs ?? current.DurationMs,
                dateModified: now,
                indexNumber: parsed.EpisodeNumber);
    }

    private async Task<Result<RefreshSummary>> FailAsync(PodcastShow show, Error error, CancellationToken cancellationToken)
    {
        var failures = show.FailureCount + 1;
        await store.SaveShowAsync(show with
        {
            FailureCount = failures,
            LastError = error.Code,
            NextRefreshAt = RefreshSchedule.AfterFailure(time.GetUtcNow(), failures, options.Value),
        }, cancellationToken).ConfigureAwait(false);
        return error;
    }

    private PodcastShow Succeeded(PodcastShow show, FeedFetch fetch, DateTimeOffset now, TimeSpan? timeToLive) => show with
    {
        ETag = fetch.ETag,
        LastModified = fetch.LastModified,
        LastRefreshedAt = now,
        NextRefreshAt = RefreshSchedule.AfterSuccess(now, timeToLive, options.Value),
        FailureCount = 0,
        LastError = null,
    };

    private static PodcastEpisode ToEpisode(Guid episodeId, PodcastShow show, ParsedEpisode parsed) =>
        new(episodeId, show.LibraryId, show.ShowId, parsed.FeedGuid, parsed.EnclosureUrl)
        {
            EnclosureType = parsed.EnclosureType,
            EnclosureLength = parsed.EnclosureLength,
            PublishedAt = parsed.PublishedAt,
            SeasonNumber = parsed.SeasonNumber,
            EpisodeNumber = parsed.EpisodeNumber,
            EpisodeType = parsed.EpisodeType,
            IsExplicit = parsed.IsExplicit,
            Description = parsed.Description,
            Link = parsed.Link,
            ImageUrl = parsed.ImageUrl,
        };
}
