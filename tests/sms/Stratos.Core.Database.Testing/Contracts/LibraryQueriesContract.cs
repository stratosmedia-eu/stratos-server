// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Libraries.Queries;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="ILibraryQueries"/> must have on every database provider (DB-05).
/// Each provider's test project derives one class from it.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class LibraryQueriesContract(TestDatabase database) : RepositoryContract(database)
{
    /// <summary>Verifies that a stored library comes back as the API's read model, with its roots.</summary>
    [Fact]
    public async Task GetByIdAsync_KnownLibrary_ReturnsReadModelWithRoots()
    {
        // Arrange
        var queries = await GetAsync<ILibraryQueries>();
        var library = await SeedLibraryAsync(rootCount: 2);

        // Act
        var dto = await queries.GetByIdAsync(library.Id, Cancel);

        // Assert
        dto.Should().NotBeNull();
        dto.Name.Should().Be(library.Name);
        dto.MediaType.Should().Be(library.MediaType);
        dto.CreatedAt.Should().Be(library.CreatedAt);
        dto.UpdatedAt.Should().Be(library.UpdatedAt);
        dto.LastScanAt.Should().BeNull();
        dto.Content.Should().Be(LibraryContent.Films);
        dto.Roots.Should().BeEquivalentTo(library.Roots.Select(root => new LibraryRootDto(root.Kind, root.Location, root.Id)));
    }

    /// <summary>Verifies that the read model tells whether a root has a logon and carries nothing of it.</summary>
    [Fact]
    public async Task GetByIdAsync_RootWithLogon_ReportsHasCredentialsOnly()
    {
        // Arrange
        var queries = await GetAsync<ILibraryQueries>();
        var library = TestDataFactory.CreateLibrary(rootCount: 2);
        var withLogon = library.Roots[1] with { CredentialsRef = "logon-ref-5" };
        var stored = Core.Libraries.Library.Create(library.Id, library.Name, library.MediaType, [library.Roots[0], withLogon], library.PluginId, library.CreatedAt, library.UpdatedAt, library.Content).Value;
        (await (await GetAsync<Core.Libraries.ILibraryRepository>()).AddAsync(stored, Cancel)).IsSuccess.Should().BeTrue();

        // Act
        var dto = await queries.GetByIdAsync(library.Id, Cancel);

        // Assert
        dto!.Roots!.Single(root => root.Id == withLogon.Id).HasCredentials.Should().BeTrue();
        dto.Roots!.Single(root => root.Id == library.Roots[0].Id).HasCredentials.Should().BeFalse();
        System.Text.Json.JsonSerializer.Serialize(dto).Should().NotContain("logon-ref-5");
    }

    /// <summary>Verifies that a root reports since when it is offline and when it was last seen (NSRC-05).</summary>
    [Fact]
    public async Task GetByIdAsync_RootOfflineThenSeen_ReportsReachability()
    {
        // Arrange
        var queries = await GetAsync<ILibraryQueries>();
        var scanStore = await GetAsync<Stratos.Core.Scanning.IScanStore>();
        var library = await SeedLibraryAsync();
        var rootId = library.Roots[0].Id;
        var since = new DateTimeOffset(2026, 10, 17, 8, 0, 0, TimeSpan.Zero);

        // Act
        await scanStore.MarkRootOfflineAsync(rootId, since, Cancel);
        var offline = (await queries.GetByIdAsync(library.Id, Cancel))!.Roots!.Single();
        await scanStore.MarkRootOnlineAsync(rootId, since.AddHours(1), Cancel);
        var online = (await queries.GetByIdAsync(library.Id, Cancel))!.Roots!.Single();

        // Assert
        offline.OfflineSince.Should().Be(since);
        offline.LastSeenAt.Should().BeNull();
        online.OfflineSince.Should().BeNull();
        online.LastSeenAt.Should().Be(since.AddHours(1));
    }

    /// <summary>Verifies that the time of the last whole-root scan is stored and shows on the root and the library (GAPS #49).</summary>
    [Fact]
    public async Task GetByIdAsync_RootScanned_ReportsLastScan()
    {
        // Arrange
        var queries = await GetAsync<ILibraryQueries>();
        var scanStore = await GetAsync<Stratos.Core.Scanning.IScanStore>();
        var library = await SeedLibraryAsync(rootCount: 2);
        var first = new DateTimeOffset(2026, 10, 17, 8, 0, 0, TimeSpan.Zero);

        // Act
        var never = await queries.GetByIdAsync(library.Id, Cancel);
        await scanStore.MarkRootScannedAsync(library.Roots[0].Id, first, Cancel);
        await scanStore.MarkRootScannedAsync(library.Roots[1].Id, first.AddHours(2), Cancel);
        var scanned = await queries.GetByIdAsync(library.Id, Cancel);

        // Assert
        never!.LastScanAt.Should().BeNull();
        scanned!.LastScanAt.Should().Be(first.AddHours(2));
        scanned.Roots!.Single(root => root.Id == library.Roots[0].Id).LastScanAt.Should().Be(first);
    }

    /// <summary>Verifies that the read model carries what a video library holds (films, series), in the list too.</summary>
    [Fact]
    public async Task GetByIdAsync_SeriesLibrary_ReturnsItsContent()
    {
        // Arrange
        var queries = await GetAsync<ILibraryQueries>();
        var library = await SeedLibraryAsync(content: LibraryContent.Series);

        // Act
        var dto = await queries.GetByIdAsync(library.Id, Cancel);
        var listed = (await queries.ListAsync(Cancel)).Single(each => each.Id == library.Id);

        // Assert
        dto!.Content.Should().Be(LibraryContent.Series);
        listed.Content.Should().Be(LibraryContent.Series);
    }

    /// <summary>Verifies that a library nobody stored is not found.</summary>
    [Fact]
    public async Task GetByIdAsync_UnknownId_ReturnsNull()
    {
        // Arrange
        var queries = await GetAsync<ILibraryQueries>();

        // Act
        var dto = await queries.GetByIdAsync(Guid.CreateVersion7(), Cancel);

        // Assert
        dto.Should().BeNull();
    }

    /// <summary>Verifies that the list holds every library with its roots, ordered by name regardless of case.</summary>
    [Fact]
    public async Task ListAsync_SeveralLibraries_ReturnsReadModelsOrderedByName()
    {
        // Arrange
        var queries = await GetAsync<ILibraryQueries>();
        var suffix = Guid.CreateVersion7().ToString("N")[^8..];
        var second = await SeedLibraryAsync(rootCount: 2, name: $"Beta {suffix}");
        var first = await SeedLibraryAsync(name: $"alpha {suffix}");

        // Act
        var listed = (await queries.ListAsync(Cancel)).Where(dto => dto.Id == first.Id || dto.Id == second.Id).ToArray();

        // Assert
        listed.Select(dto => dto.Id).Should().Equal(first.Id, second.Id);
        listed[0].Roots.Should().HaveCount(1);
        listed[1].Roots.Should().HaveCount(2);
    }

    /// <summary>
    /// Verifies the visibility filter on the list (D-13): an account that sees every library gets all of them, a guest only
    /// the ones it was given, and the read models carry no roots.
    /// </summary>
    [Fact]
    public async Task ListVisibleAsync_GuestWithOneLibrary_ReturnsOnlyThatOneWithoutRoots()
    {
        // Arrange
        var queries = await GetAsync<ILibraryQueries>();
        var household = await SeedAccountAsync(hasAllLibraries: true);
        var guest = await SeedAccountAsync(hasAllLibraries: false);
        var given = await SeedLibraryAsync(rootCount: 2);
        var hidden = await SeedLibraryAsync();
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(guest.Id, [given.Id], Cancel);

        // Act
        var forGuest = await queries.ListVisibleAsync(guest.Profiles[0].Id, Cancel);
        var forHousehold = await queries.ListVisibleAsync(household.Profiles[0].Id, Cancel);
        var forNobody = await queries.ListVisibleAsync(Guid.CreateVersion7(), Cancel);

        // Assert
        forGuest.Select(dto => dto.Id).Should().Equal(given.Id);
        forGuest[0].Roots.Should().BeNull();
        forGuest[0].Name.Should().Be(given.Name);
        forHousehold.Select(dto => dto.Id).Should().Contain([given.Id, hidden.Id]);
        forNobody.Should().BeEmpty();
    }
}
