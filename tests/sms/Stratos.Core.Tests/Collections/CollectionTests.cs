// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Collections;
using Stratos.Sdk.Collections;

namespace Stratos.Core.Tests.Collections;

/// <summary>Tests the rules the <see cref="Collection"/> aggregate guards (COLL-01).</summary>
public sealed class CollectionTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that a new collection trims its name, sorts by it when no sort name is given, and starts empty.</summary>
    [Fact]
    public void Create_NameOnly_TrimsAndSortsByName()
    {
        // Act
        var collection = Collection.Create(Guid.CreateVersion7(), null, "  Minions ", null, null, CollectionOrder.Release, null, _now).Value;

        // Assert
        collection.Name.Should().Be("Minions");
        collection.SortName.Should().Be("Minions");
        collection.IsServerCollection.Should().BeTrue();
        collection.Items.Should().BeEmpty();
        collection.DateModified.Should().Be(_now);
    }

    /// <summary>Verifies that texts that break their rules are refused with their own errors.</summary>
    /// <param name="name">The name.</param>
    /// <param name="sortName">The sort name.</param>
    /// <param name="overview">The description.</param>
    /// <param name="code">The expected error code.</param>
    [Theory]
    [InlineData(" ", null, null, "collection.nameInvalid")]
    [InlineData("A\u0001B", null, null, "collection.nameInvalid")]
    [InlineData("Minions", "", null, "collection.sortNameInvalid")]
    [InlineData("Minions", null, "   ", "collection.overviewInvalid")]
    public void Create_InvalidText_IsRefused(string name, string? sortName, string? overview, string code)
    {
        // Act
        var result = Collection.Create(Guid.CreateVersion7(), null, name, sortName, overview, CollectionOrder.Release, null, _now);

        // Assert
        result.Error.Code.Should().Be(code);
    }

    /// <summary>Verifies that a description keeps its line breaks, and that names longer than 200 characters are refused.</summary>
    [Fact]
    public void Create_LineBreaksAndLongName_KeepsBreaksAndRefusesLongName()
    {
        // Act
        var withBreaks = Collection.Create(Guid.CreateVersion7(), null, "A", null, "One.\nTwo.", CollectionOrder.Release, null, _now);
        var tooLong = Collection.Create(Guid.CreateVersion7(), null, new string('a', 201), null, null, CollectionOrder.Release, null, _now);

        // Assert
        withBreaks.Value.Overview.Should().Be("One.\nTwo.");
        tooLong.Error.Should().Be(CollectionErrors.NameInvalid);
    }

    /// <summary>Verifies that a profile collection cannot be automatic.</summary>
    [Fact]
    public void Create_ProfileCollectionWithSource_Throws()
    {
        // Act
        var create = () => Collection.Create(
            Guid.CreateVersion7(), Guid.CreateVersion7(), "Mine", null, null, CollectionOrder.Release, new CollectionSource(CollectionSource.TmdbCollection, "1"), _now);

        // Assert
        create.Should().Throw<ArgumentException>();
    }

    /// <summary>Verifies adding: at a position, each title once, the limit, and an invalid position changing nothing.</summary>
    [Fact]
    public void AddItems_BadPositionAndTooMany_InsertsAndRefuses()
    {
        // Arrange
        var collection = NewCollection();
        Guid a = Guid.CreateVersion7(), b = Guid.CreateVersion7(), c = Guid.CreateVersion7();
        collection.AddItems([a, b], null, isAutomatic: false, _now);

        // Act
        var inserted = collection.AddItems([c, a, c], 1, isAutomatic: false, _now.AddMinutes(1));
        var badIndex = collection.AddItems([Guid.CreateVersion7()], 4, isAutomatic: false, _now);
        var tooMany = collection.AddItems([.. Enumerable.Range(0, Collection.MaxItems).Select(_ => Guid.CreateVersion7())], null, isAutomatic: false, _now);

        // Assert
        inserted.IsSuccess.Should().BeTrue();
        collection.Items.Select(item => item.ItemId).Should().Equal(a, c, b);
        collection.DateModified.Should().Be(_now.AddMinutes(1));
        badIndex.Error.Should().Be(CollectionErrors.IndexInvalid);
        tooMany.Error.Should().Be(CollectionErrors.TooManyItems);
        collection.Items.Should().HaveCount(3);
    }

    /// <summary>
    /// Verifies that removing a title from an automatic collection excludes it, that adding it back by hand lifts the
    /// exclusion, and that automation adding it again does not.
    /// </summary>
    [Fact]
    public void RemoveItem_AutomaticCollection_ExcludesUntilAddedByHand()
    {
        // Arrange
        var collection = Collection.Create(
            Guid.CreateVersion7(), null, "Minions", null, null, CollectionOrder.Release, new CollectionSource(CollectionSource.TmdbCollection, "86066"), _now).Value;
        var film = Guid.CreateVersion7();
        collection.AddItems([film], null, isAutomatic: true, _now);

        // Act
        var removed = collection.RemoveItem(film, _now);
        var exclusionsAfterRemove = collection.Exclusions.Select(exclusion => exclusion.ItemId).ToArray();
        collection.AddItems([film], null, isAutomatic: true, _now);
        var exclusionsAfterAutomatic = collection.Exclusions.Count;
        collection.RemoveItem(film, _now);
        collection.AddItems([film], null, isAutomatic: false, _now);
        var missing = collection.RemoveItem(Guid.CreateVersion7(), _now);

        // Assert
        removed.IsSuccess.Should().BeTrue();
        exclusionsAfterRemove.Should().Equal(film);
        exclusionsAfterAutomatic.Should().Be(1);
        collection.Exclusions.Should().BeEmpty();
        collection.Items.Single().IsAutomatic.Should().BeFalse();
        missing.Error.Code.Should().Be("collection.notMember");
    }

    /// <summary>Verifies that removing from a collection made by hand records no exclusion.</summary>
    [Fact]
    public void RemoveItem_HandMadeCollection_RecordsNoExclusion()
    {
        // Arrange
        var collection = NewCollection();
        var film = Guid.CreateVersion7();
        collection.AddItems([film], null, isAutomatic: false, _now);

        // Act
        collection.RemoveItem(film, _now);

        // Assert
        collection.Items.Should().BeEmpty();
        collection.Exclusions.Should().BeEmpty();
    }

    /// <summary>Verifies batch removal validates the whole request and excludes each removed title from automation.</summary>
    [Fact]
    public void RemoveItems_AutomaticCollection_ValidatesAllTitlesBeforeChangingIt()
    {
        // Arrange
        var source = new CollectionSource(CollectionSource.TmdbCollection, "123");
        var collection = Collection.Create(Guid.CreateVersion7(), null, "Saga", null, null, CollectionOrder.Release, source, _now).Value;
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        var absent = Guid.CreateVersion7();
        collection.AddItems([first, second], null, isAutomatic: true, _now);

        // Act
        var invalid = collection.RemoveItems([first, absent], _now.AddMinutes(1));
        var retained = collection.Items.Select(item => item.ItemId).ToArray();
        var removed = collection.RemoveItems([first, second, first], _now.AddMinutes(2));

        // Assert
        invalid.Error.Should().Be(CollectionErrors.NotMember(absent));
        retained.Should().Equal(first, second);
        removed.IsSuccess.Should().BeTrue();
        collection.Items.Should().BeEmpty();
        collection.Exclusions.Select(item => item.ItemId).Should().BeEquivalentTo([first, second]);
    }

    /// <summary>Verifies reordering: the named titles first, the others after them as they were, and the order becomes manual.</summary>
    [Fact]
    public void Reorder_SomeTitles_PutsThemFirstAndMakesTheOrderManual()
    {
        // Arrange
        var collection = NewCollection();
        Guid a = Guid.CreateVersion7(), b = Guid.CreateVersion7(), c = Guid.CreateVersion7(), d = Guid.CreateVersion7();
        collection.AddItems([a, b, c, d], null, isAutomatic: false, _now);

        // Act
        var reordered = collection.Reorder([c, a], _now);
        var duplicate = collection.Reorder([a, a], _now);
        var stranger = collection.Reorder([Guid.CreateVersion7()], _now);

        // Assert
        reordered.IsSuccess.Should().BeTrue();
        collection.Items.Select(item => item.ItemId).Should().Equal(c, a, b, d);
        collection.Order.Should().Be(CollectionOrder.Manual);
        duplicate.Error.Should().Be(CollectionErrors.OrderInvalid);
        stranger.Error.Code.Should().Be("collection.notMember");
    }

    /// <summary>Verifies that an update changes every field, and that an invalid one changes nothing.</summary>
    [Fact]
    public void Update_ValidAndInvalidInput_AppliesOrRefuses()
    {
        // Arrange
        var collection = NewCollection();

        // Act
        var updated = collection.Update("The Lord of the Rings", "Lord of the Rings", "Middle-earth.", CollectionOrder.Manual, _now.AddDays(1));
        var invalid = collection.Update("", null, null, CollectionOrder.Release, _now.AddDays(2));

        // Assert
        updated.IsSuccess.Should().BeTrue();
        invalid.Error.Should().Be(CollectionErrors.NameInvalid);
        collection.Name.Should().Be("The Lord of the Rings");
        collection.SortName.Should().Be("Lord of the Rings");
        collection.Overview.Should().Be("Middle-earth.");
        collection.Order.Should().Be(CollectionOrder.Manual);
        collection.DateModified.Should().Be(_now.AddDays(1));
    }

    /// <summary>Verifies that the stored form refuses a title twice, as a database row could never hold it.</summary>
    [Fact]
    public void Constructor_DuplicateTitle_Throws()
    {
        // Arrange
        var film = Guid.CreateVersion7();

        // Act
        var create = () => new Collection(
            Guid.CreateVersion7(), null, "A", "A", null, CollectionOrder.Release, null, _now, _now, [new(film, false, _now), new(film, true, _now)], []);

        // Assert
        create.Should().Throw<ArgumentException>();
    }

    private static Collection NewCollection() =>
        Collection.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), "Favourites", null, null, CollectionOrder.Release, null, _now).Value;
}
