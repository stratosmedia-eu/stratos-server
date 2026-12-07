// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Podcasts.Data;
using Stratos.Plugin.Podcasts.Model;

namespace Stratos.Plugin.Podcasts.Tests.Refresh;

/// <summary>The podcast store in memory, for the handler tests; the real one has its own contract suite on both databases.</summary>
internal sealed class InMemoryPodcastStore : IPodcastStore
{
    private readonly Dictionary<Guid, PodcastShow> _shows = [];
    private readonly Dictionary<Guid, PodcastEpisode> _episodes = [];

    /// <summary>Gets the stored episodes.</summary>
    public IReadOnlyCollection<PodcastEpisode> Episodes => _episodes.Values;

    /// <inheritdoc/>
    public Task<Guid?> FindShowAsync(Guid libraryId, Uri feedUrl, CancellationToken cancellationToken = default) =>
        Task.FromResult(_shows.Values.FirstOrDefault(show => show.LibraryId == libraryId && show.FeedUrl.AbsoluteUri == feedUrl.AbsoluteUri)?.ShowId);

    /// <inheritdoc/>
    public Task<PodcastShow?> GetShowAsync(Guid showId, CancellationToken cancellationToken = default) => Task.FromResult(_shows.GetValueOrDefault(showId));

    /// <inheritdoc/>
    public Task SaveShowAsync(PodcastShow show, CancellationToken cancellationToken = default)
    {
        _shows[show.ShowId] = show;
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<PodcastShow>> ListDueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PodcastShow>>([.. _shows.Values.Where(show => show.NextRefreshAt <= now).OrderBy(show => show.NextRefreshAt).Take(limit)]);

    /// <inheritdoc/>
    public Task<IReadOnlyDictionary<string, Guid>> GetEpisodeIdsAsync(Guid showId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<string, Guid>>(_episodes.Values.Where(episode => episode.ShowId == showId).ToDictionary(episode => episode.FeedGuid, episode => episode.EpisodeId));

    /// <inheritdoc/>
    public Task<PodcastEpisode?> GetEpisodeAsync(Guid episodeId, CancellationToken cancellationToken = default) => Task.FromResult(_episodes.GetValueOrDefault(episodeId));

    /// <inheritdoc/>
    public Task SaveEpisodeAsync(PodcastEpisode episode, CancellationToken cancellationToken = default)
    {
        _episodes[episode.EpisodeId] = episode;
        return Task.CompletedTask;
    }
}
