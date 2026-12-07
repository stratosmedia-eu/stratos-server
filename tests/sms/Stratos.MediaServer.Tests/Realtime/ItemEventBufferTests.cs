// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Realtime;

namespace Stratos.MediaServer.Tests.Realtime;

/// <summary>Tests how <see cref="ItemEventBuffer"/> folds the events of one item into one change (GAPS #55).</summary>
public sealed class ItemEventBufferTests
{
    /// <summary>
    /// Verifies the merge rules.
    /// </summary>
    /// <param name="first">The first change recorded.</param>
    /// <param name="second">The second change recorded.</param>
    /// <param name="expected">The one change that remains.</param>
    [Theory]
    [InlineData(ItemChange.Added, ItemChange.Updated, ItemChange.Added)]
    [InlineData(ItemChange.Added, ItemChange.Removed, ItemChange.Removed)]
    [InlineData(ItemChange.Updated, ItemChange.Updated, ItemChange.Updated)]
    [InlineData(ItemChange.Updated, ItemChange.Removed, ItemChange.Removed)]
    [InlineData(ItemChange.Removed, ItemChange.Added, ItemChange.Updated)]
    public void Record_TwoChangesOfOneItem_LeavesOne(ItemChange first, ItemChange second, ItemChange expected)
    {
        // Arrange
        var buffer = new ItemEventBuffer();
        var item = Guid.CreateVersion7();
        var library = Guid.CreateVersion7();

        // Act
        buffer.Record(item, library, first);
        buffer.Record(item, library, second);
        var drained = buffer.Drain();

        // Assert
        drained.Should().ContainSingle().Which.Should().Be(new PendingItemChange(item, library, expected));
    }

    /// <summary>Verifies that draining empties the buffer.</summary>
    [Fact]
    public void Drain_Twice_SecondIsEmpty()
    {
        // Arrange
        var buffer = new ItemEventBuffer();
        buffer.Record(Guid.CreateVersion7(), Guid.CreateVersion7(), ItemChange.Added);

        // Act
        var first = buffer.Drain();
        var second = buffer.Drain();

        // Assert
        first.Should().HaveCount(1);
        second.Should().BeEmpty();
    }
}
