// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Playback;

namespace Stratos.Core.Items.Queries;

/// <summary>The location of a visible item's detection data.</summary>
public sealed record ItemSegmentTarget
{
    /// <summary>Gets the episode's parent used for the cache, or <see langword="null"/> for an item with no episode cache.</summary>
    public Guid? SeasonId { get; init; }
}

/// <summary>Reads detected playback segments once the item's visibility has been checked.</summary>
public interface IItemSegmentSource
{
    /// <summary>Reads the displayed segments in the episode's cache.</summary>
    /// <param name="seasonId">The parent identifier of the episode.</param>
    /// <param name="itemId">The episode.</param>
    /// <param name="cancellationToken">Token to cancel the read.</param>
    /// <returns>The stored, displayable segments, or an empty list.</returns>
    Task<IReadOnlyList<ItemSegmentDto>> ReadAsync(Guid seasonId, Guid itemId, CancellationToken cancellationToken);
}

/// <summary>The visible playback segments shared by the native and Jellyfin-compatible APIs.</summary>
/// <param name="items">Looks up items with the profile's content access.</param>
/// <param name="source">Reads the existing episode detection data.</param>
public sealed class ItemSegmentsQuery(IItemBrowseQueries items, IItemSegmentSource source)
{
    /// <summary>Gets the timeline segments of an item the profile may see.</summary>
    /// <param name="itemId">The requested item or video library view.</param>
    /// <param name="profileId">The profile asking.</param>
    /// <param name="cancellationToken">Token to cancel the query.</param>
    /// <returns>The segments, or <see langword="null"/> when the target is missing or hidden.</returns>
    public async Task<IReadOnlyList<ItemSegmentDto>?> GetAsync(Guid itemId, Guid profileId, CancellationToken cancellationToken = default)
    {
        var target = await items.GetSegmentTargetAsync(itemId, profileId, cancellationToken).ConfigureAwait(false);
        if (target is null)
        {
            var views = await items.ListViewsAsync(profileId, cancellationToken).ConfigureAwait(false);
            return views.Any(view => view.Id == itemId) ? [] : null;
        }

        return target.SeasonId is { } seasonId
            ? await source.ReadAsync(seasonId, itemId, cancellationToken).ConfigureAwait(false)
            : [];
    }
}
