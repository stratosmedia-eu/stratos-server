// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Accounts;
using Stratos.Core.Collections;
using Stratos.Sdk.Collections;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="ICollectionRepository"/> must have on every database provider (COLL-01): the aggregate round
/// trips with its members in order and its exclusions, one collection per automatic source, and the cascades (a deleted
/// title leaves its collections, a deleted profile takes its collections along). Each provider's test project derives one class.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class CollectionRepositoryContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that an automatic server collection comes back by identifier and by source with every field and its titles in order.</summary>
    [Fact]
    public async Task AddAsync_ServerCollection_ComesBackByIdAndBySource()
    {
        // Arrange
        var repository = await GetAsync<ICollectionRepository>();
        var library = await SeedLibraryAsync();
        var first = await SeedItemAsync(library.Id);
        var second = await SeedItemAsync(library.Id);
        var source = new CollectionSource(CollectionSource.TmdbCollection, "86066");
        var collection = NewCollection(null, "Minions", source);
        collection.AddItems([second.Id, first.Id], null, isAutomatic: true, _now).IsSuccess.Should().BeTrue();

        // Act
        await repository.AddAsync(collection, Cancel);
        var byId = await repository.GetByIdAsync(collection.Id, Cancel);
        var bySource = await repository.FindBySourceAsync(source, Cancel);

        // Assert
        byId.Should().BeEquivalentTo(collection, options => options.WithStrictOrdering());
        bySource!.Id.Should().Be(collection.Id);
        (await repository.FindBySourceAsync(source with { Key = "1" }, Cancel)).Should().BeNull();
        (await repository.GetByIdAsync(Guid.CreateVersion7(), Cancel)).Should().BeNull();
    }

    /// <summary>
    /// Verifies that an update stores the new fields, the members in their new order and the exclusions, and that it
    /// answers <c>false</c> for a collection that is gone.
    /// </summary>
    [Fact]
    public async Task UpdateAsync_ChangedCollection_StoresFieldsMembersAndExclusions()
    {
        // Arrange
        var repository = await GetAsync<ICollectionRepository>();
        var library = await SeedLibraryAsync();
        var items = new[] { await SeedItemAsync(library.Id), await SeedItemAsync(library.Id), await SeedItemAsync(library.Id) };
        var collection = NewCollection(null, "Star Wars", new CollectionSource(CollectionSource.TmdbCollection, "10"));
        collection.AddItems([items[0].Id, items[1].Id], null, isAutomatic: true, _now);
        await repository.AddAsync(collection, Cancel);
        var later = _now.AddHours(1);

        // Act
        collection.Update("Star Wars Saga", "Star Wars", "Long ago.", CollectionOrder.Release, later).IsSuccess.Should().BeTrue();
        collection.AddItems([items[2].Id], 0, isAutomatic: false, later);
        collection.RemoveItem(items[0].Id, later);
        collection.Reorder([items[1].Id], later);
        var stored = await repository.UpdateAsync(collection, Cancel);
        var reloaded = await repository.GetByIdAsync(collection.Id, Cancel);
        var gone = await repository.UpdateAsync(NewCollection(null, "Nowhere"), Cancel);

        // Assert
        stored.Should().BeTrue();
        gone.Should().BeFalse();
        reloaded.Should().BeEquivalentTo(collection, options => options.WithStrictOrdering());
        reloaded!.Items.Select(item => item.ItemId).Should().Equal(items[1].Id, items[2].Id);
        reloaded.Exclusions.Select(exclusion => exclusion.ItemId).Should().Equal(items[0].Id);
        reloaded.Order.Should().Be(CollectionOrder.Manual);
    }

    /// <summary>Verifies that one automatic source makes one collection: a second with the same source is refused.</summary>
    [Fact]
    public async Task AddAsync_SameSourceTwice_IsRefused()
    {
        // Arrange
        var repository = await GetAsync<ICollectionRepository>();
        var source = new CollectionSource(CollectionSource.ComicStoryArc, "civil war");
        await repository.AddAsync(NewCollection(null, "Civil War", source), Cancel);

        // Act
        var second = () => repository.AddAsync(NewCollection(null, "Civil War (again)", source), Cancel);

        // Assert
        await second.Should().ThrowAsync<Exception>();
        (await repository.FindBySourceAsync(source, Cancel))!.Name.Should().Be("Civil War");
    }

    /// <summary>
    /// Verifies the cascades: a title deleted from its library leaves the collection, a deleted collection leaves its
    /// titles alone, and a profile's collections go with the profile's account.
    /// </summary>
    [Fact]
    public async Task Delete_TitleCollectionAndAccount_Cascade()
    {
        // Arrange
        var repository = await GetAsync<ICollectionRepository>();
        var library = await SeedLibraryAsync();
        var kept = await SeedItemAsync(library.Id);
        var deletedItem = await SeedItemAsync(library.Id);
        var account = await SeedAccountAsync();
        var server = NewCollection(null, "Server");
        server.AddItems([kept.Id, deletedItem.Id], null, isAutomatic: false, _now);
        var own = NewCollection(account.Profiles[0].Id, "Own");
        own.AddItems([kept.Id], null, isAutomatic: false, _now);
        await repository.AddAsync(server, Cancel);
        await repository.AddAsync(own, Cancel);

        // Act
        await using (var connection = await OpenConnectionAsync())
        {
            await connection.ExecuteAsync("DELETE FROM media_items WHERE id = @Id", new { deletedItem.Id });
        }

        (await (await GetAsync<IAccountRepository>()).DeleteAsync(account.Id, Cancel)).Should().BeTrue();
        var afterItem = await repository.GetByIdAsync(server.Id, Cancel);
        var afterAccount = await repository.GetByIdAsync(own.Id, Cancel);
        var deleted = await repository.DeleteAsync(server.Id, Cancel);
        var deletedAgain = await repository.DeleteAsync(server.Id, Cancel);

        // Assert
        afterItem!.Items.Select(item => item.ItemId).Should().Equal(kept.Id);
        afterAccount.Should().BeNull();
        deleted.Should().BeTrue();
        deletedAgain.Should().BeFalse();
        (await repository.GetByIdAsync(server.Id, Cancel)).Should().BeNull();
        await using var check = await OpenConnectionAsync();
        (await check.ExecuteScalarAsync<long>("SELECT count(*) FROM media_items WHERE id = @Id", new { kept.Id })).Should().Be(1);
    }

    /// <summary>Verifies the checks of the table: a profile collection cannot be automatic.</summary>
    [Fact]
    public async Task Insert_AutomaticProfileCollection_IsRejected()
    {
        // Arrange
        var account = await SeedAccountAsync();
        await using var connection = await OpenConnectionAsync();

        // Act
        var insert = () => connection.ExecuteAsync(
            """
            INSERT INTO collections (id, profile_id, name, sort_name, item_order, source, source_key, date_created, date_modified)
            VALUES (@Id, @ProfileId, 'Mine', 'Mine', 'release', 'tmdbCollection', '1', @Now, @Now)
            """,
            new { Id = Guid.CreateVersion7(), ProfileId = account.Profiles[0].Id, Now = _now });

        // Assert
        (await insert.Should().ThrowAsync<Exception>()).Which.Message.Should().Contain("collections_source_only_for_server");
    }

    private static Collection NewCollection(Guid? profileId, string name, CollectionSource? source = null) =>
        Collection.Create(Guid.CreateVersion7(), profileId, name, null, null, CollectionOrder.Release, source, _now).Value;
}
