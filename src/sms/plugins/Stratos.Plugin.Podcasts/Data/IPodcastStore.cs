// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Podcasts.Model;

namespace Stratos.Plugin.Podcasts.Data;

/// <summary>The podcasts plugin's tables: each podcast with its feed and refresh state, and each episode (POD-01).</summary>
public interface IPodcastStore
{
    /// <summary>Finds the podcast a library follows at a feed address.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="feedUrl">The feed's address (compared in its normalized form, <see cref="Uri.AbsoluteUri"/>).</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The podcast's item, or <c>null</c>.</returns>
    Task<Guid?> FindShowAsync(Guid libraryId, Uri feedUrl, CancellationToken cancellationToken = default);

    /// <summary>Gets a podcast's details.</summary>
    /// <param name="showId">The podcast's item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The details, or <c>null</c>.</returns>
    Task<PodcastShow?> GetShowAsync(Guid showId, CancellationToken cancellationToken = default);

    /// <summary>Stores a podcast's details; its item must exist.</summary>
    /// <param name="show">The details.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when they are stored.</returns>
    Task SaveShowAsync(PodcastShow show, CancellationToken cancellationToken = default);

    /// <summary>Lists the podcasts whose refresh is due, the longest overdue first.</summary>
    /// <param name="now">The current time.</param>
    /// <param name="limit">The most to return.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The podcasts.</returns>
    Task<IReadOnlyList<PodcastShow>> ListDueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken = default);

    /// <summary>Gets a podcast's episodes by the feed's identifier.</summary>
    /// <param name="showId">The podcast's item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The episodes' items by feed identifier.</returns>
    Task<IReadOnlyDictionary<string, Guid>> GetEpisodeIdsAsync(Guid showId, CancellationToken cancellationToken = default);

    /// <summary>Gets an episode's details.</summary>
    /// <param name="episodeId">The episode's item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The details, or <c>null</c>.</returns>
    Task<PodcastEpisode?> GetEpisodeAsync(Guid episodeId, CancellationToken cancellationToken = default);

    /// <summary>Stores an episode's details; its item and its podcast must exist.</summary>
    /// <param name="episode">The details.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when they are stored.</returns>
    Task SaveEpisodeAsync(PodcastEpisode episode, CancellationToken cancellationToken = default);
}
