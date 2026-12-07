// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Libraries.Queries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Core.Storage.Queries;
using NSubstitute;
using Stratos.Core.Libraries;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Tests.Storage;

/// <summary>Tests for <see cref="StoragePlacesHandler"/>: the storage places list and its health (LIB-10).</summary>
public sealed class StoragePlacesHandlerTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 30, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that roots of two libraries in the same folder share one place, that a root whose space is unknown keeps its place without space, and that an offline root is marked.</summary>
    [Fact]
    public async Task ListAsync_RootsInTheSameFolder_ShareOnePlace()
    {
        // Arrange
        var films = Guid.CreateVersion7();
        var series = Guid.CreateVersion7();
        var share = Guid.CreateVersion7();
        var libraries = Substitute.For<ILibraryQueries>();
        libraries.ListAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<LibraryDto>>(
        [
            new LibraryDto(films, "Films", MediaType.Video, _now, _now, [new LibraryRootDto(StorageKind.Local, "/media/video", Guid.CreateVersion7(), LastScanAt: _now)]),
            new LibraryDto(series, "Series", MediaType.Video, _now, _now, [new LibraryRootDto(StorageKind.Local, "/media/video", Guid.CreateVersion7(), OfflineSince: _now)]),
            new LibraryDto(share, "Share", MediaType.Video, _now, _now, [new LibraryRootDto(StorageKind.Smb, "//nas/media", Guid.CreateVersion7())]),
        ]));
        var handler = new StoragePlacesHandler(libraries, [new FakeSpace(StorageKind.Local, new StorageSpace(100, 1000)), new FakeSpace(StorageKind.Smb, StorageErrors.SpaceUnavailable("Not read."))], Substitute.For<ILibraryRepository>(), new StorageRootResolver(Substitute.For<IStorageCredentialStore>()));

        // Act
        var places = await handler.ListAsync(TestContext.Current.CancellationToken);

        // Assert
        places.Select(place => (place.Kind, place.Location, place.Roots.Count)).Should().Equal((StorageKind.Local, "/media/video", 2), (StorageKind.Smb, "//nas/media", 1));
        places[0].Roots.Should().Contain(root => root.LibraryName == "Films" && root.Online && root.FreeBytes == 100 && root.TotalBytes == 1000 && root.LastScanAt == _now);
        places[0].Roots.Should().Contain(root => root.LibraryName == "Series" && !root.Online && root.OfflineSince == _now);
        places[1].Roots.Should().ContainSingle().Which.FreeBytes.Should().BeNull("the share cannot say its space");
    }

    /// <summary>Verifies that the space of a share is read with the logon saved for its root (GAPS #26).</summary>
    [Fact]
    public async Task ListAsync_SmbRootWithLogon_ReadsTheSpaceWithThatLogon()
    {
        // Arrange
        var rootId = Guid.CreateVersion7();
        var libraries = Substitute.For<ILibraryQueries>();
        libraries.ListAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<LibraryDto>>(
            [new LibraryDto(Guid.CreateVersion7(), "Share", MediaType.Video, _now, _now, [new LibraryRootDto(StorageKind.Smb, "smb://nas/media", rootId)])]));
        var stored = LibraryRoot.Create(rootId, StorageKind.Smb, "smb://nas/media").Value with { CredentialsRef = "ref1" };
        var repository = Substitute.For<ILibraryRepository>();
        repository.GetRootAsync(rootId, Arg.Any<CancellationToken>()).Returns(stored);
        var store = Substitute.For<IStorageCredentialStore>();
        var logon = new StorageCredentials("ana", "tajna");
        store.FindAsync("ref1", Arg.Any<CancellationToken>()).Returns(logon);
        var space = new CapturingSpace();

        // Act
        await new StoragePlacesHandler(libraries, [space], repository, new StorageRootResolver(store)).ListAsync(TestContext.Current.CancellationToken);

        // Assert
        space.Root!.Credentials.Should().Be(logon);
    }

    private sealed class CapturingSpace : IStorageSpaceProvider
    {
        public StorageKind Kind => StorageKind.Smb;

        public StorageRoot? Root { get; private set; }

        public Task<Result<StorageSpace>> GetSpaceAsync(StorageRoot root, CancellationToken cancellationToken = default)
        {
            Root = root;
            return Task.FromResult<Result<StorageSpace>>(new StorageSpace(1, 2));
        }
    }

    private sealed class FakeSpace(StorageKind kind, Result<StorageSpace> result) : IStorageSpaceProvider
    {
        public StorageKind Kind { get; } = kind;

        public Task<Result<StorageSpace>> GetSpaceAsync(StorageRoot root, CancellationToken cancellationToken = default) => Task.FromResult(result);
    }
}
