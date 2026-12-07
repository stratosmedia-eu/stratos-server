// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Items.Queries;
using Stratos.Core.Libraries;
using Stratos.Sdk.Paging;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// Both providers order titles the same way (DB-05.2): the general Unicode order, in which č, ć, đ, š, ž are
/// variants of c, d, s, z and case does not decide. A server can switch providers (D-15) without its
/// libraries changing order.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class TitleOrderContract(TestDatabase database) : RepositoryContract(database)
{
    /// <summary>The titles in the order every provider must list them (checked against SQLite and PostgreSQL).</summary>
    private static readonly string[] _expected =
        ["Čarobnjak", "Ćup", "Cvijet", "Dan", "Đavo", "dobro", "Dune", "Sol", "Šuma", "Žaba", "Zorro"];

    private static readonly string[] _shuffled = ["Zorro", "Žaba", "Šuma", "Sol", "Ćup", "Dune", "Đavo", "Cvijet", "Čarobnjak", "dobro", "Dan"];

    /// <summary>Verifies the order of item titles in a library page, in the children of an item, and in the repository.</summary>
    [Fact]
    public async Task Items_TitlesWithCroatianLetters_AreOrderedTheSameOnEveryProvider()
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var repository = await GetAsync<IMediaItemRepository>();
        var account = await SeedAccountAsync();
        var library = await SeedLibraryAsync();
        var parent = await SeedItemAsync(library.Id, title: "Parent");
        foreach (var title in _shuffled)
        {
            await SeedItemAsync(library.Id, parentId: parent.Id, title: title);
        }

        // Act
        var children = await queries.ListChildrenAsync(parent.Id, account.Profiles[0].Id, Cancel);
        var stored = await repository.GetChildrenAsync(parent.Id, Cancel);

        // Assert
        children.Select(item => item.Title).Should().Equal(_expected);
        stored.Select(item => item.Title).Should().Equal(_expected);
    }

    /// <summary>Verifies the order of top-level titles, which is the order of the library page the paging index serves.</summary>
    [Fact]
    public async Task ListByLibraryAsync_TitlesWithCroatianLetters_AreOrderedTheSameOnEveryProvider()
    {
        // Arrange
        var queries = await GetAsync<IMediaItemQueries>();
        var account = await SeedAccountAsync();
        var library = await SeedLibraryAsync();
        foreach (var title in _shuffled)
        {
            await SeedItemAsync(library.Id, title: title);
        }

        // Act
        var page = await queries.ListByLibraryAsync(library.Id, account.Profiles[0].Id, new PageRequest(1, 50), Cancel);

        // Assert
        page.Items.Select(item => item.Title).Should().Equal(_expected);
    }

    /// <summary>Verifies the order of library names.</summary>
    [Fact]
    public async Task ListAsync_NamesWithCroatianLetters_AreOrderedTheSameOnEveryProvider()
    {
        // Arrange
        var repository = await GetAsync<ILibraryRepository>();
        foreach (var name in _shuffled)
        {
            await SeedLibraryAsync(name: name);
        }

        // Act
        var libraries = (await repository.ListAsync(Cancel)).Where(library => _shuffled.Contains(library.Name));

        // Assert
        libraries.Select(library => library.Name).Should().Equal(_expected);
    }
}
