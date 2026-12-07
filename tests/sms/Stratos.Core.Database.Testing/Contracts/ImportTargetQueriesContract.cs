// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Migration.Plex;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IImportTargetQueries"/> must have on every database provider (MIG-01.2). Each provider's test
/// project derives one class from it.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class ImportTargetQueriesContract(TestDatabase database) : RepositoryContract(database)
{
    /// <summary>Verifies that a film comes back with its external IDs, its root's location and its relative path.</summary>
    [Fact]
    public async Task ListVideoItemsAsync_FilmWithFile_ReturnsIdsAndPath()
    {
        // Arrange
        var queries = await GetAsync<IImportTargetQueries>();
        var library = await SeedLibraryAsync();
        var root = library.Roots[0];
        var film = TestDataFactory.CreateMediaItem(library.Id, root.Id, withExternalIds: true);
        (await (await GetAsync<Stratos.Core.Items.IMediaItemRepository>()).AddAsync(film, Cancel)).IsSuccess.Should().BeTrue();

        // Act
        var items = await queries.ListVideoItemsAsync(Cancel);

        // Assert
        var found = items.Should().ContainSingle(item => item.Id == film.Id).Subject;
        found.Kind.Should().Be("movie");
        found.ExternalIds.Should().Contain("tmdb", "603").And.Contain("imdb", "tt0133093");
        found.Files.Should().ContainSingle().Which.Should().Match<ImportTargetFile>(file => file.RootLocation == root.Location && file.Path == film.Path);
    }

    /// <summary>Verifies that the profile identifiers of every account come back.</summary>
    [Fact]
    public async Task ListProfileIdsAsync_AccountWithProfiles_ReturnsThem()
    {
        // Arrange
        var queries = await GetAsync<IImportTargetQueries>();
        var account = await SeedAccountAsync(extraProfiles: 1);

        // Act
        var ids = await queries.ListProfileIdsAsync(Cancel);

        // Assert
        ids.Should().Contain(account.Profiles.Select(profile => profile.Id));
    }
}
