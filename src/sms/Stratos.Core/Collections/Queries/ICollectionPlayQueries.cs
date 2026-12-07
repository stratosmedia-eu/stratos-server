// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Collections;

namespace Stratos.Core.Collections.Queries;

/// <summary>One playable title of a collection with where the asking profile is in it (COLL-03.2).</summary>
/// <param name="ItemId">The title.</param>
/// <param name="IsPlayed">Whether the profile has played it to the end.</param>
/// <param name="PositionMs">Where the profile stopped, in milliseconds; 0 when it was not started.</param>
public sealed record CollectionPlayMember(Guid ItemId, bool IsPlayed, long PositionMs);

/// <summary>Reads what to play for a collection (COLL-03.2). Both database providers implement it.</summary>
public interface ICollectionPlayQueries
{
    /// <summary>Lists the titles of a collection that have something to play and that the profile may see, with the profile's progress.</summary>
    /// <param name="collectionId">The collection. The caller has checked that the profile may see it.</param>
    /// <param name="profileId">The asking profile.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Movies, episodes, tracks, audiobooks, podcast episodes and home videos in the collection's order (release or by hand); empty when there are none.</returns>
    Task<IReadOnlyList<CollectionPlayMember>> ListPlayableAsync(Guid collectionId, Guid profileId, CancellationToken cancellationToken = default);
}

/// <summary>Builds what to play for a collection from its playable titles.</summary>
public static class CollectionPlayback
{
    /// <summary>Chooses where to start: at the first title the profile has not played, resuming it where it stopped.</summary>
    /// <param name="collectionId">The collection.</param>
    /// <param name="members">The playable titles in the collection's order.</param>
    /// <returns>
    /// The queue. When every title is played it starts again at the first, from its beginning; an empty collection gives an empty queue.
    /// </returns>
    public static CollectionPlayQueueDto BuildQueue(Guid collectionId, IReadOnlyList<CollectionPlayMember> members)
    {
        ArgumentNullException.ThrowIfNull(members);
        var start = -1;
        for (var index = 0; index < members.Count && start < 0; index++)
        {
            start = members[index].IsPlayed ? -1 : index;
        }

        return new CollectionPlayQueueDto(
            collectionId,
            [.. members.Select(member => member.ItemId)],
            Math.Max(start, 0),
            start < 0 ? 0 : members[start].PositionMs);
    }
}
