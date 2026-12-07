// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="ILibraryRepository"/> must have on every database provider (DB-05).
/// Each provider's test project derives one class from it.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class LibraryRepositoryContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly string[] _words = ["gamma", "Beta", "alpha"];
    private static readonly DateTimeOffset _seen = new(2026, 10, 11, 8, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that a library nobody stored is not found.</summary>
    [Fact]
    public async Task GetByIdAsync_UnknownId_ReturnsNull()
    {
        // Arrange
        var repository = await GetAsync<ILibraryRepository>();

        // Act
        var library = await repository.GetByIdAsync(Guid.CreateVersion7(), Cancel);

        // Assert
        library.Should().BeNull();
    }

    /// <summary>Verifies that a stored library comes back with every field and all of its roots.</summary>
    [Fact]
    public async Task AddAsync_LibraryWithTwoRoots_ComesBackFromGetById()
    {
        // Arrange
        var repository = await GetAsync<ILibraryRepository>();
        var library = TestDataFactory.CreateLibrary(rootCount: 2);

        // Act
        var result = await repository.AddAsync(library, Cancel);
        var stored = await repository.GetByIdAsync(library.Id, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        stored.Should().BeEquivalentTo(library, options => options.WithoutStrictOrdering());
    }

    /// <summary>Verifies that one root is found by its identifier with the reference of its logon, and an unknown identifier is not found.</summary>
    [Fact]
    public async Task GetRootAsync_StoredRoot_ReturnsItWithItsCredentialsRef()
    {
        // Arrange
        var repository = await GetAsync<ILibraryRepository>();
        var library = TestDataFactory.CreateLibrary(rootCount: 2);
        var withLogon = library.Roots[1] with { CredentialsRef = "logon-ref-1" };
        var stored = Library.Create(library.Id, library.Name, library.MediaType, [library.Roots[0], withLogon], library.PluginId, library.CreatedAt, library.UpdatedAt, library.Content).Value;
        (await repository.AddAsync(stored, Cancel)).IsSuccess.Should().BeTrue();

        // Act
        var found = await repository.GetRootAsync(withLogon.Id, Cancel);
        var plain = await repository.GetRootAsync(library.Roots[0].Id, Cancel);
        var unknown = await repository.GetRootAsync(Guid.CreateVersion7(), Cancel);

        // Assert
        found.Should().Be(withLogon);
        plain!.CredentialsRef.Should().BeNull();
        unknown.Should().BeNull();
    }

    /// <summary>Verifies that an update that carries the root as stored keeps its reference.</summary>
    [Fact]
    public async Task UpdateAsync_RootListedAgain_KeepsItsCredentialsRef()
    {
        // Arrange
        var repository = await GetAsync<ILibraryRepository>();
        var library = TestDataFactory.CreateLibrary(rootCount: 1);
        var withLogon = library.Roots[0] with { CredentialsRef = "logon-ref-2" };
        var stored = Library.Create(library.Id, library.Name, library.MediaType, [withLogon], library.PluginId, library.CreatedAt, library.UpdatedAt, library.Content).Value;
        (await repository.AddAsync(stored, Cancel)).IsSuccess.Should().BeTrue();
        var renamed = Library.Create(library.Id, "Renamed", library.MediaType, [withLogon], library.PluginId, library.CreatedAt, library.UpdatedAt.AddMinutes(1), library.Content).Value;

        // Act
        (await repository.UpdateAsync(renamed, Cancel)).IsSuccess.Should().BeTrue();

        // Assert
        (await repository.GetRootAsync(withLogon.Id, Cancel))!.CredentialsRef.Should().Be("logon-ref-2");
    }

    /// <summary>Verifies that an update writes the reference the library carries: a new one replaces the old, none removes it.</summary>
    [Fact]
    public async Task UpdateAsync_RootWithChangedOrRemovedLogon_WritesTheReference()
    {
        // Arrange
        var repository = await GetAsync<ILibraryRepository>();
        var library = TestDataFactory.CreateLibrary(rootCount: 1);
        var first = library.Roots[0] with { CredentialsRef = "logon-ref-3" };
        (await repository.AddAsync(Library.Create(library.Id, library.Name, library.MediaType, [first], library.PluginId, library.CreatedAt, library.UpdatedAt, library.Content).Value, Cancel)).IsSuccess.Should().BeTrue();

        // Act
        var changed = Library.Create(library.Id, library.Name, library.MediaType, [first with { CredentialsRef = "logon-ref-4" }], library.PluginId, library.CreatedAt, library.UpdatedAt.AddMinutes(1), library.Content).Value;
        (await repository.UpdateAsync(changed, Cancel)).IsSuccess.Should().BeTrue();
        var afterChange = (await repository.GetRootAsync(first.Id, Cancel))!.CredentialsRef;
        var removed = Library.Create(library.Id, library.Name, library.MediaType, [first with { CredentialsRef = null }], library.PluginId, library.CreatedAt, library.UpdatedAt.AddMinutes(2), library.Content).Value;
        (await repository.UpdateAsync(removed, Cancel)).IsSuccess.Should().BeTrue();
        var afterRemoval = (await repository.GetRootAsync(first.Id, Cancel))!.CredentialsRef;
        var dto = (await repository.GetByIdAsync(library.Id, Cancel))!;

        // Assert
        afterChange.Should().Be("logon-ref-4");
        afterRemoval.Should().BeNull();
        dto.Roots.Single().CredentialsRef.Should().BeNull();
    }

    /// <summary>Verifies that what a video library holds is stored and comes back, and that an update can change it.</summary>
    [Fact]
    public async Task AddAsync_FilmsLibrary_KeepsItsContentAndUpdateChangesIt()
    {
        // Arrange
        var repository = await GetAsync<ILibraryRepository>();
        var library = TestDataFactory.CreateLibrary(content: LibraryContent.Films);
        await repository.AddAsync(library, Cancel);
        var changed = Library.Create(
            library.Id, library.Name, library.MediaType, library.Roots, library.PluginId, library.CreatedAt, library.UpdatedAt.AddMinutes(1), LibraryContent.Series).Value;

        // Act
        var stored = await repository.GetByIdAsync(library.Id, Cancel);
        var result = await repository.UpdateAsync(changed, Cancel);
        var updated = await repository.GetByIdAsync(library.Id, Cancel);

        // Assert
        stored!.Content.Should().Be(LibraryContent.Films);
        result.IsSuccess.Should().BeTrue();
        updated!.Content.Should().Be(LibraryContent.Series);
    }

    /// <summary>Verifies that library names are unique whatever their case, and that the failed add stores nothing.</summary>
    [Fact]
    public async Task AddAsync_NameDiffersOnlyInCase_ReturnsNameTakenAndStoresNothing()
    {
        // Arrange
        var repository = await GetAsync<ILibraryRepository>();
        var first = TestDataFactory.CreateLibrary(name: $"Filmovi {Guid.CreateVersion7():N}");
        await repository.AddAsync(first, Cancel);
        var second = TestDataFactory.CreateLibrary(name: first.Name.ToUpperInvariant());

        // Act
        var result = await repository.AddAsync(second, Cancel);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(LibraryErrors.NameTaken);
        (await repository.GetByIdAsync(second.Id, Cancel)).Should().BeNull();
    }

    /// <summary>Verifies that every library is listed, ordered by name the way people read it (case and accents do not decide).</summary>
    [Fact]
    public async Task ListAsync_SeveralLibraries_ReturnsThemOrderedByName()
    {
        // Arrange
        var repository = await GetAsync<ILibraryRepository>();
        var suffix = Guid.CreateVersion7().ToString("N")[^8..];
        var libraries = _words.Select(word => TestDataFactory.CreateLibrary(name: $"{word} {suffix}")).ToArray();
        foreach (var library in libraries)
        {
            await repository.AddAsync(library, Cancel);
        }

        // Act
        var listed = (await repository.ListAsync(Cancel)).Where(library => libraries.Any(own => own.Id == library.Id)).ToArray();

        // Assert
        listed.Select(library => library.Name).Should().Equal($"alpha {suffix}", $"Beta {suffix}", $"gamma {suffix}");
    }

    /// <summary>
    /// Verifies the rule from DB-03 that a root which stays keeps its row: the scanner's state columns survive an
    /// update, a removed root goes, and a new root arrives.
    /// </summary>
    [Fact]
    public async Task UpdateAsync_RootsChanged_KeepsTheRowOfARootThatStays()
    {
        // Arrange
        var repository = await GetAsync<ILibraryRepository>();
        var library = await SeedLibraryAsync(rootCount: 2);
        var (kept, removed) = (library.Roots[0], library.Roots[1]);
        await using var connection = await OpenConnectionAsync();
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE library_roots SET last_seen_at = @Seen WHERE id = @Id", new { Seen = _seen, kept.Id }, cancellationToken: Cancel));
        var added = TestDataFactory.CreateLibraryRoot();
        var changed = Library.Create(
            library.Id, $"{library.Name} renamed", library.MediaType, [kept, added], library.PluginId, library.CreatedAt, library.UpdatedAt.AddMinutes(1), library.Content).Value;

        // Act
        var result = await repository.UpdateAsync(changed, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        (await repository.GetByIdAsync(library.Id, Cancel)).Should().BeEquivalentTo(changed, options => options.WithoutStrictOrdering());
        var lastSeen = await connection.ExecuteScalarAsync<DateTimeOffset?>(new CommandDefinition(
            "SELECT last_seen_at FROM library_roots WHERE id = @Id", new { kept.Id }, cancellationToken: Cancel));
        lastSeen.Should().Be(_seen);
        (await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT count(*) FROM library_roots WHERE id = @Id", new { removed.Id }, cancellationToken: Cancel))).Should().Be(0);
    }

    /// <summary>Verifies that removing a root also removes the items found through it, instead of failing on them.</summary>
    [Fact]
    public async Task UpdateAsync_RootWithItemsRemoved_DeletesItsItems()
    {
        // Arrange
        var repository = await GetAsync<ILibraryRepository>();
        var items = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync(rootCount: 2);
        var onKept = await SeedItemAsync(library.Id, library.Roots[0].Id);
        var onRemoved = await SeedItemAsync(library.Id, library.Roots[1].Id);
        var changed = Library.Create(
            library.Id, library.Name, library.MediaType, [library.Roots[0]], library.PluginId, library.CreatedAt, library.UpdatedAt.AddMinutes(1), library.Content).Value;

        // Act
        var result = await repository.UpdateAsync(changed, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        (await items.GetByIdAsync(onRemoved.Id, Cancel)).Should().BeNull();
        (await items.GetByIdAsync(onKept.Id, Cancel)).Should().NotBeNull();
    }

    /// <summary>Verifies that only the items of the asked roots are counted, and none of another library's.</summary>
    [Fact]
    public async Task CountItemsInRootsAsync_TwoRoots_CountsOnlyTheAskedOnes()
    {
        // Arrange
        var repository = await GetAsync<ILibraryRepository>();
        var library = await SeedLibraryAsync(rootCount: 2);
        var other = await SeedLibraryAsync();
        await SeedItemAsync(library.Id, library.Roots[0].Id);
        await SeedItemAsync(library.Id, library.Roots[0].Id);
        await SeedItemAsync(library.Id, library.Roots[1].Id);
        await SeedItemAsync(other.Id, other.Roots[0].Id);

        // Act
        var first = await repository.CountItemsInRootsAsync(library.Id, [library.Roots[0].Id], Cancel);
        var both = await repository.CountItemsInRootsAsync(library.Id, [library.Roots[0].Id, library.Roots[1].Id], Cancel);
        var foreignRoot = await repository.CountItemsInRootsAsync(library.Id, [other.Roots[0].Id], Cancel);
        var none = await repository.CountItemsInRootsAsync(library.Id, [], Cancel);

        // Assert
        first.Should().Be(2);
        both.Should().Be(3);
        foreignRoot.Should().Be(0);
        none.Should().Be(0);
    }

    /// <summary>Verifies that updating a library nobody stored reports it as missing.</summary>
    [Fact]
    public async Task UpdateAsync_UnknownLibrary_ReturnsNotFound()
    {
        // Arrange
        var repository = await GetAsync<ILibraryRepository>();
        var library = TestDataFactory.CreateLibrary();

        // Act
        var result = await repository.UpdateAsync(library, Cancel);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(LibraryErrors.NotFound(library.Id));
    }

    /// <summary>Verifies that a rename to the name of another library fails and leaves the library as it was.</summary>
    [Fact]
    public async Task UpdateAsync_NameOfAnotherLibrary_ReturnsNameTakenAndChangesNothing()
    {
        // Arrange
        var repository = await GetAsync<ILibraryRepository>();
        var other = await SeedLibraryAsync();
        var library = await SeedLibraryAsync();
        var renamed = Library.Create(
            library.Id, other.Name, library.MediaType, library.Roots, library.PluginId, library.CreatedAt, library.UpdatedAt.AddMinutes(1), library.Content).Value;

        // Act
        var result = await repository.UpdateAsync(renamed, Cancel);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(LibraryErrors.NameTaken);
        (await repository.GetByIdAsync(library.Id, Cancel)).Should().BeEquivalentTo(library, options => options.WithoutStrictOrdering());
    }

    /// <summary>Verifies that deleting a library takes its roots and all of its items with it.</summary>
    [Fact]
    public async Task DeleteAsync_LibraryWithItems_DeletesRootsAndItems()
    {
        // Arrange
        var repository = await GetAsync<ILibraryRepository>();
        var items = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var series = await SeedItemAsync(library.Id, title: "Series");
        var episode = await SeedItemAsync(library.Id, library.Roots[0].Id, series.Id);

        // Act
        var deleted = await repository.DeleteAsync(library.Id, Cancel);

        // Assert
        deleted.Should().BeTrue();
        (await repository.GetByIdAsync(library.Id, Cancel)).Should().BeNull();
        (await items.GetByIdAsync(series.Id, Cancel)).Should().BeNull();
        (await items.GetByIdAsync(episode.Id, Cancel)).Should().BeNull();
        await using var connection = await OpenConnectionAsync();
        (await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT count(*) FROM library_roots WHERE library_id = @Id", new { library.Id }, cancellationToken: Cancel))).Should().Be(0);
    }

    /// <summary>Verifies that deleting a library nobody stored reports false.</summary>
    [Fact]
    public async Task DeleteAsync_UnknownId_ReturnsFalse()
    {
        // Arrange
        var repository = await GetAsync<ILibraryRepository>();

        // Act
        var deleted = await repository.DeleteAsync(Guid.CreateVersion7(), Cancel);

        // Assert
        deleted.Should().BeFalse();
    }
}
