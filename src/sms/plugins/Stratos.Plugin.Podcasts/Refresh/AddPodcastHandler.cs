// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Plugin.Podcasts.Data;
using Stratos.Plugin.Podcasts.Feeds;
using Stratos.Plugin.Podcasts.Model;
using Stratos.Sdk;

namespace Stratos.Plugin.Podcasts.Refresh;

/// <summary>
/// Adds a podcast to a podcast library by its feed address: the feed is fetched and read first, so nothing is stored
/// for an address that is refused, unreachable, or not a feed. Who may add one, and the per-account subscriptions, are
/// POD-02's; this is the command they call.
/// </summary>
/// <param name="libraries">The server's libraries.</param>
/// <param name="items">The server's items.</param>
/// <param name="store">The podcast tables.</param>
/// <param name="client">Fetches feeds through the address guard.</param>
/// <param name="refresher">Stores what the feed says.</param>
/// <param name="ids">Makes item IDs.</param>
/// <param name="events">Tells the rest of the server about the new item.</param>
/// <param name="time">The clock.</param>
/// <param name="options">The plugin's settings.</param>
internal sealed class AddPodcastHandler(
    ILibraryRepository libraries,
    IMediaItemRepository items,
    IPodcastStore store,
    PodcastFeedClient client,
    RefreshPodcastHandler refresher,
    IIdGenerator ids,
    IEventPublisher events,
    TimeProvider time,
    IOptions<PodcastOptions> options)
{
    /// <summary>Adds a podcast.</summary>
    /// <param name="libraryId">The podcast library.</param>
    /// <param name="feedUrl">The feed's address as the user gave it.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The new podcast's item; <see cref="PodcastErrors.FeedUrlInvalid"/>; <see cref="PodcastErrors.NotAPodcastLibrary"/>;
    /// <see cref="PodcastErrors.FeedExists"/>; or why the feed could not be fetched or read (the address guard's refusal
    /// is <see cref="PodcastErrors.FeedAddressBlocked"/>).
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<Guid>> AddAsync(Guid libraryId, string feedUrl, CancellationToken cancellationToken = default)
    {
        if (PodcastText.Url(feedUrl) is not { } url || url.AbsoluteUri.Length > PodcastText.MaxUrlLength)
        {
            return PodcastErrors.FeedUrlInvalid;
        }

        var library = await libraries.GetByIdAsync(libraryId, cancellationToken).ConfigureAwait(false);
        if (library is not { MediaType: MediaType.Podcast })
        {
            return PodcastErrors.NotAPodcastLibrary;
        }

        if (await store.FindShowAsync(libraryId, url, cancellationToken).ConfigureAwait(false) is not null)
        {
            return PodcastErrors.FeedExists;
        }

        var fetched = await client.FetchAsync(url, etag: null, lastModified: null, cancellationToken).ConfigureAwait(false);
        if (fetched.IsFailure)
        {
            return fetched.Error;
        }

        var feed = PodcastFeedParser.Parse(fetched.Value.Document, options.Value.MaxFeedBytes, options.Value.MaxEpisodes);
        if (feed.IsFailure)
        {
            return feed.Error;
        }

        var now = time.GetUtcNow();
        var item = MediaItem.Create(ids.NewId(), libraryId, ItemKind.Podcast, feed.Value.Title, now);
        if (item.IsFailure)
        {
            return item.Error;
        }

        var added = await items.AddAsync(item.Value, cancellationToken).ConfigureAwait(false);
        if (added.IsFailure)
        {
            return added.Error;
        }

        await events.PublishAsync(new ItemAdded(item.Value.Id, libraryId, ItemKind.Podcast, now), cancellationToken).ConfigureAwait(false);
        var show = new PodcastShow(item.Value.Id, libraryId, url) { NextRefreshAt = now };
        await store.SaveShowAsync(show, cancellationToken).ConfigureAwait(false);
        var applied = await refresher.ApplyAsync(show, item.Value, fetched.Value, feed.Value, cancellationToken).ConfigureAwait(false);
        return applied.IsFailure ? applied.Error : item.Value.Id;
    }
}
