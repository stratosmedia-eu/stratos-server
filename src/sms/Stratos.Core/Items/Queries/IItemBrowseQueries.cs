// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Items.Queries;

/// <summary>
/// The read side of browsing (code-style.md, CQRS): lists and single items shaped for the screen, with the
/// profile's progress, without loading domain entities. The REST API and the Jellyfin-compatible API both read through it.
/// </summary>
/// <remarks>Every method applies the visibility filter of the profile (DECISIONS.md D-13).</remarks>
public interface IItemBrowseQueries
{
    /// <summary>Lists the video libraries the profile may see, by name.</summary>
    /// <param name="profileId">The profile asking.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The libraries, each with what it holds.</returns>
    Task<IReadOnlyList<BrowseView>> ListViewsAsync(Guid profileId, CancellationToken cancellationToken = default);

    /// <summary>Gets one library the profile may see, for any media type.</summary>
    /// <param name="id">The library.</param>
    /// <param name="profileId">The profile asking.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The library, or <see langword="null"/> when it is missing or hidden.</returns>
    Task<BrowseView?> GetViewAsync(Guid id, Guid profileId, CancellationToken cancellationToken = default);

    /// <summary>Lists items.</summary>
    /// <param name="query">What to list.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The slice asked for and the number of items that match.</returns>
    Task<BrowsePage> QueryAsync(BrowseQuery query, CancellationToken cancellationToken = default);

    /// <summary>Gets one item with its streams and certification.</summary>
    /// <param name="id">The item.</param>
    /// <param name="profileId">The profile asking.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The item, or <see langword="null"/> when it does not exist or its library is not visible to the profile.</returns>
    Task<BrowseItem?> GetAsync(Guid id, Guid profileId, CancellationToken cancellationToken = default);

    /// <summary>Locates a visible item and its episode detection cache, if it has one.</summary>
    /// <param name="id">The item.</param>
    /// <param name="profileId">The profile asking.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The target, or <see langword="null"/> when the item is missing or hidden.</returns>
    Task<ItemSegmentTarget?> GetSegmentTargetAsync(Guid id, Guid profileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the episodes to watch next (PROG-02.2): for each series in which the profile has played an episode, the first
    /// unplayed regular episode (not a special) after the one played last, newest activity first. A series whose next episode
    /// is already started is left out, because "Continue watching" shows it.
    /// </summary>
    /// <param name="profileId">The profile asking; only libraries it may see count.</param>
    /// <param name="limit">The most episodes to return.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The episodes, at most one per series.</returns>
    Task<IReadOnlyList<BrowseItem>> ListNextUpAsync(Guid profileId, int limit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the episode to play next in one series (CAPI-04): the first unplayed regular episode (not a special) after the one
    /// played last, or the first regular episode when the profile has not started the series. An episode that is already started
    /// is returned too, with its user data.
    /// </summary>
    /// <param name="profileId">The profile asking; only libraries it may see count.</param>
    /// <param name="seriesId">The series.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The episode, or <see langword="null"/> when everything is played, the series has no regular episode, or it is not visible.</returns>
    Task<BrowseItem?> GetNextUpForSeriesAsync(Guid profileId, Guid seriesId, CancellationToken cancellationToken = default);
}
