// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Collections.Queries;

namespace Stratos.Core.Tests.Collections;

/// <summary>Tests for <see cref="CollectionPlayback"/> (COLL-03.2): where playing a collection starts.</summary>
public sealed class CollectionPlaybackTests
{
    private static readonly Guid _collection = Guid.CreateVersion7();

    /// <summary>Verifies that the queue starts at the first title not played, resuming where the profile stopped in it.</summary>
    [Fact]
    public void BuildQueue_SomePlayed_StartsAtTheFirstUnplayedTitleWhereItStopped()
    {
        // Arrange
        var (a, b, c) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());

        // Act
        var queue = CollectionPlayback.BuildQueue(_collection, [new(a, true, 0), new(b, false, 90_000), new(c, false, 0)]);

        // Assert
        queue.CollectionId.Should().Be(_collection);
        queue.ItemIds.Should().Equal(a, b, c);
        (queue.StartIndex, queue.StartPositionMs).Should().Be((1, 90_000L));
    }

    /// <summary>Verifies that nothing played starts at the first title, everything played starts over, and nothing to play is an empty queue.</summary>
    [Fact]
    public void BuildQueue_NothingOrEverythingPlayedOrEmpty_StartsAtTheBeginning()
    {
        // Arrange
        var (a, b) = (Guid.CreateVersion7(), Guid.CreateVersion7());

        // Act
        var fresh = CollectionPlayback.BuildQueue(_collection, [new(a, false, 0), new(b, false, 0)]);
        var allPlayed = CollectionPlayback.BuildQueue(_collection, [new(a, true, 5_000), new(b, true, 0)]);
        var empty = CollectionPlayback.BuildQueue(_collection, []);

        // Assert
        (fresh.StartIndex, fresh.StartPositionMs).Should().Be((0, 0L));
        (allPlayed.StartIndex, allPlayed.StartPositionMs).Should().Be((0, 0L));
        allPlayed.ItemIds.Should().Equal(a, b);
        (empty.ItemIds, empty.StartIndex, empty.StartPositionMs).Should().Be((empty.ItemIds, 0, 0L));
        empty.ItemIds.Should().BeEmpty();
    }
}
