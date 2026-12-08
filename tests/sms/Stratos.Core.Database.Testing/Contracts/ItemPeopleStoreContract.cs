// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Items;
using Stratos.Core.People;
using Stratos.Sdk.Items;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IItemPeopleStore"/> must have on every database provider (VID-07): people come back in credits order,
/// a replace swaps all of an item's people, and deleting the item deletes them. Each provider's test project derives one class.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class ItemPeopleStoreContract(TestDatabase database) : RepositoryContract(database)
{
    /// <summary>Verifies that a replace stores the people in ordinal order with all fields, and that a second replace swaps them.</summary>
    [Fact]
    public async Task ReplaceAsync_ThenList_ReturnsThePeopleInOrder()
    {
        // Arrange
        var store = await GetAsync<IItemPeopleStore>();
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        var other = await SeedItemAsync(library.Id);
        await store.ReplaceAsync(other.Id, [new ItemPerson(other.Id, 0, PersonKind.Actor, "Somebody Else", null, null, null)], Cancel);
        ItemPerson[] people =
        [
            new(item.Id, 2, PersonKind.Director, "Lana Example", null, 1234567890123, "https://image.example/lana.jpg", "Director"),
            new(item.Id, 0, PersonKind.Actor, "Keanu Example", "Neo", 6384, "https://image.example/keanu.jpg"),
            new(item.Id, 1, PersonKind.Actor, "Carrie Example", null, null, null),
        ];

        // Act
        await store.ReplaceAsync(item.Id, people, Cancel);
        var stored = await store.ListAsync(item.Id, Cancel);
        await store.ReplaceAsync(item.Id, [people[0] with { Ordinal = 0 }], Cancel);
        var replaced = await store.ListAsync(item.Id, Cancel);

        // Assert
        stored.Select(person => person with { PersonId = null }).Should().Equal(people.OrderBy(person => person.Ordinal));
        stored.Should().OnlyContain(person => person.PersonId != null && person.PersonId != Guid.Empty);
        var director = replaced.Should().ContainSingle().Which;
        director.Name.Should().Be("Lana Example");
        director.PersonId.Should().Be(stored[2].PersonId);
        (await store.ListAsync(other.Id, Cancel)).Should().ContainSingle("another item's people are not touched");
    }

    /// <summary>Verifies that a person who appears in two items (the same TMDb id) is stored once, and that each item keeps its own credit.</summary>
    [Fact]
    public async Task ReplaceAsync_SamePersonInTwoItems_IsStoredOnce()
    {
        // Arrange
        var store = await GetAsync<IItemPeopleStore>();
        var library = await SeedLibraryAsync();
        var first = await SeedItemAsync(library.Id);
        var second = await SeedItemAsync(library.Id);

        // Act
        await store.ReplaceAsync(first.Id, [new ItemPerson(first.Id, 0, PersonKind.Actor, "Shared Actor", "Role A", 900, null)], Cancel);
        await store.ReplaceAsync(second.Id, [new ItemPerson(second.Id, 0, PersonKind.Actor, "Shared Actor", "Role B", 900, null)], Cancel);
        await using var connection = await OpenConnectionAsync();
        var stored = await connection.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM people WHERE name = 'Shared Actor'");

        // Assert
        stored.Should().Be(1);
        var firstCredit = (await store.ListAsync(first.Id, Cancel)).Should().ContainSingle().Which;
        var secondCredit = (await store.ListAsync(second.Id, Cancel)).Should().ContainSingle().Which;
        firstCredit.Role.Should().Be("Role A");
        secondCredit.Role.Should().Be("Role B");
        firstCredit.PersonId.Should().NotBeNull().And.Be(secondCredit.PersonId);
        var person = await (await GetAsync<IPersonStore>()).GetAsync(firstCredit.PersonId.GetValueOrDefault(), Cancel);
        Assert.NotNull(person);
        person.Name.Should().Be("Shared Actor");
    }

    /// <summary>Verifies that crew of any job come back with their job and department, and directors and writers keep their parts (VID-08.2b).</summary>
    [Fact]
    public async Task ReplaceAsync_CrewJobsAndDepartments_RoundTrip()
    {
        // Arrange
        var store = await GetAsync<IItemPeopleStore>();
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        ItemPerson[] people =
        [
            new(item.Id, 0, PersonKind.Director, "Dir Example", null, 11, null, "Director", "Directing"),
            new(item.Id, 1, PersonKind.Writer, "Writer Example", null, 12, null, "Screenplay", "Writing"),
            new(item.Id, 2, PersonKind.Crew, "Editor Example", null, 13, null, "Editor", "Editing"),
            new(item.Id, 3, PersonKind.Crew, "Unknown Job", null, null, null, null, null),
        ];

        // Act
        await store.ReplaceAsync(item.Id, people, Cancel);
        var stored = await store.ListAsync(item.Id, Cancel);

        // Assert
        stored.Select(person => person with { PersonId = null }).Should().Equal(people);
        stored.Should().OnlyContain(person => person.PersonId != null && person.PersonId != Guid.Empty);
    }

    /// <summary>Verifies that a person of another item is refused, and that deleting the item deletes its people.</summary>
    [Fact]
    public async Task ReplaceAsync_ForeignPersonRefused_AndItemDeleteCascades()
    {
        // Arrange
        var store = await GetAsync<IItemPeopleStore>();
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        await store.ReplaceAsync(item.Id, [new ItemPerson(item.Id, 0, PersonKind.Writer, "Writer Example", "Screenplay", null, null)], Cancel);

        // Act
        var foreign = () => store.ReplaceAsync(item.Id, [new ItemPerson(Guid.CreateVersion7(), 0, PersonKind.Actor, "X", null, null, null)], Cancel);
        await (await GetAsync<IMediaItemRepository>()).DeleteAsync(item.Id, Cancel);

        // Assert
        await foreign.Should().ThrowAsync<ArgumentException>();
        (await store.ListAsync(item.Id, Cancel)).Should().BeEmpty();
    }
}
