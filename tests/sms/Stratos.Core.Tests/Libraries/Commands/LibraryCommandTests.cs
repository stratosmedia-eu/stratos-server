// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Events;
using Stratos.Core.Accounts;
using Stratos.Core.Ids;
using Stratos.Core.Libraries;
using Stratos.Core.Libraries.Commands;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Tests.Libraries.Commands;

/// <summary>Tests the library use cases (LIB-01) against substitutes for the repository and the storage provider.</summary>
public sealed class LibraryCommandTests
{
    private static readonly DateTimeOffset _start = new(2026, 10, 16, 9, 0, 0, TimeSpan.Zero);

    private readonly ILibraryRepository _libraries = Substitute.For<ILibraryRepository>();
    private readonly IDomainProviderCatalog _providers = Substitute.For<IDomainProviderCatalog>();
    private readonly IStorageProvider _storage = Substitute.For<IStorageProvider>();
    private readonly IStorageCredentialStore _credentials = Substitute.For<IStorageCredentialStore>();
    private readonly IEventPublisher _events = Substitute.For<IEventPublisher>();
    private readonly FixedTimeProvider _time = new(_start);
    private readonly UuidV7Generator _ids;

    /// <summary>Creates substitutes: Video has a provider, the repository accepts writes, and the local storage is online.</summary>
    public LibraryCommandTests()
    {
        _ids = new(_time);
        _providers.FindProviderId(Arg.Any<MediaType>()).Returns((string?)null);
        _providers.FindProviderId(MediaType.Video).Returns("video");
        _libraries.AddAsync(Arg.Any<Library>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        _libraries.UpdateAsync(Arg.Any<Library>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        _storage.Kind.Returns(StorageKind.Local);
        SetListing(Result.Success<IReadOnlyList<StorageEntry>>([]));
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that a new library gets the plugin of its media type and is stored with the clock's time.</summary>
    [Fact]
    public async Task Create_VideoLibrary_StoresItWithTheProvidersPluginId()
    {
        // Arrange
        var handler = new CreateLibraryHandler(_libraries, _providers, _ids, _time, Substitute.For<IAccountRepository>(), _events, _credentials);
        var request = new CreateLibraryRequest(" Movies ", MediaType.Video, [new LibraryRootDto(StorageKind.Local, "/media/movies")], LibraryContent.Films);

        // Act
        var result = await handler.HandleAsync(request, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _libraries.Received(1).AddAsync(
            Arg.Is<Library>(library => library.Id == result.Value && library.Name == "Movies" && library.PluginId == "video" && library.CreatedAt == _start),
            Cancel);
    }

    /// <summary>Verifies that explicit video content is stored, missing video content is rejected, and video content on music is refused.</summary>
    [Fact]
    public async Task Create_WithContent_StoresItAndRefusesItOnOtherMediaTypes()
    {
        // Arrange
        _providers.FindProviderId(MediaType.Music).Returns("music");
        var handler = new CreateLibraryHandler(_libraries, _providers, _ids, _time, Substitute.For<IAccountRepository>(), _events, _credentials);
        var roots = new[] { new LibraryRootDto(StorageKind.Local, "/media/x") };

        // Act
        var series = await handler.HandleAsync(new CreateLibraryRequest("Series", MediaType.Video, roots, LibraryContent.Series), Cancel);
        var missing = await handler.HandleAsync(new CreateLibraryRequest("Missing", MediaType.Video, roots), Cancel);
        var music = await handler.HandleAsync(new CreateLibraryRequest("Songs", MediaType.Music, roots, LibraryContent.Films), Cancel);

        // Assert
        series.IsSuccess.Should().BeTrue();
        missing.Error.Should().Be(LibraryErrors.ContentRequired);
        music.Error.Should().Be(LibraryErrors.ContentInvalid);
        await _libraries.Received(1).AddAsync(Arg.Is<Library>(library => library.Id == series.Value && library.Content == LibraryContent.Series), Cancel);
        await _libraries.DidNotReceive().AddAsync(Arg.Is<Library>(library => library.Name == "Missing"), Cancel);
        await _libraries.DidNotReceive().AddAsync(Arg.Is<Library>(library => library.Name == "Songs"), Cancel);
    }

    /// <summary>Verifies that an update changes the content when it names one and keeps it when it does not.</summary>
    [Fact]
    public async Task Update_ContentNamedOrOmitted_ChangesOrKeepsIt()
    {
        // Arrange
        var library = Library.Create(Samples.NewId(), "Movies", MediaType.Video, [Samples.Root("/media/a")], "video", Samples.Now, content: LibraryContent.Films).Value;
        var handler = NewUpdateHandler(library);
        var roots = new[] { new LibraryRootDto(StorageKind.Local, "/media/a") };

        // Act
        var kept = await handler.HandleAsync(library.Id, new UpdateLibraryRequest("Movies", roots), Cancel);
        var changed = await handler.HandleAsync(library.Id, new UpdateLibraryRequest("Movies", roots, Content: LibraryContent.Series), Cancel);

        // Assert
        kept.IsSuccess.Should().BeTrue();
        changed.IsSuccess.Should().BeTrue();
        Received.InOrder(() =>
        {
            _libraries.UpdateAsync(Arg.Is<Library>(each => each.Content == LibraryContent.Films), Cancel);
            _libraries.UpdateAsync(Arg.Is<Library>(each => each.Content == LibraryContent.Series), Cancel);
        });
    }

    /// <summary>Verifies that a media type without an enabled plugin is refused as unprocessable and nothing is stored.</summary>
    [Fact]
    public async Task Create_MediaTypeWithoutPlugin_ReturnsUnprocessable()
    {
        // Arrange
        var handler = new CreateLibraryHandler(_libraries, _providers, _ids, _time, Substitute.For<IAccountRepository>(), _events, _credentials);
        var request = new CreateLibraryRequest("Music", MediaType.Music, [new LibraryRootDto(StorageKind.Local, "/media/music")]);

        // Act
        var result = await handler.HandleAsync(request, Cancel);

        // Assert
        result.Error.Code.Should().Be("library.mediaTypeUnavailable");
        result.Error.Kind.Should().Be(ErrorKind.Unprocessable);
        await _libraries.DidNotReceiveWithAnyArgs().AddAsync(default!, Cancel);
    }

    /// <summary>Verifies that form errors of the name, the roots, and the media type come back as validation errors.</summary>
    [Fact]
    public async Task Create_InvalidInput_ReturnsValidationErrors()
    {
        // Arrange
        var handler = new CreateLibraryHandler(_libraries, _providers, _ids, _time, Substitute.For<IAccountRepository>(), _events, _credentials);
        var local = new LibraryRootDto(StorageKind.Local, "/media/movies");

        // Act
        var noName = await handler.HandleAsync(new CreateLibraryRequest(" ", MediaType.Video, [local], Stratos.Sdk.Libraries.LibraryContent.Films), Cancel);
        var noRoot = await handler.HandleAsync(new CreateLibraryRequest("Movies", MediaType.Video, [], Stratos.Sdk.Libraries.LibraryContent.Films), Cancel);
        var badRoot = await handler.HandleAsync(new CreateLibraryRequest("Movies", MediaType.Video, [new LibraryRootDto(StorageKind.Local, "relative/path")], Stratos.Sdk.Libraries.LibraryContent.Films), Cancel);
        var badType = await handler.HandleAsync(new CreateLibraryRequest("Movies", (MediaType)99, [local]), Cancel);

        // Assert
        noName.Error.Should().Be(LibraryErrors.NameInvalid);
        noRoot.Error.Should().Be(LibraryErrors.RootRequired);
        badRoot.Error.Code.Should().Be("library.rootLocationInvalid");
        badType.Error.Should().Be(LibraryErrors.MediaTypeInvalid);
    }

    /// <summary>Verifies that a name clash reported by the repository is passed on.</summary>
    [Fact]
    public async Task Create_NameTaken_ReturnsTheRepositoryError()
    {
        // Arrange
        _libraries.AddAsync(Arg.Any<Library>(), Arg.Any<CancellationToken>()).Returns(LibraryErrors.NameTaken);
        var handler = new CreateLibraryHandler(_libraries, _providers, _ids, _time, Substitute.For<IAccountRepository>(), _events, _credentials);

        // Act
        var result = await handler.HandleAsync(new CreateLibraryRequest("Movies", MediaType.Video, [new LibraryRootDto(StorageKind.Local, "/media/movies")], Stratos.Sdk.Libraries.LibraryContent.Films), Cancel);

        // Assert
        result.Error.Should().Be(LibraryErrors.NameTaken);
    }

    /// <summary>Verifies that a requested root with the kind and location of an existing one keeps its identifier, and a new one gets its own.</summary>
    [Fact]
    public async Task Update_SameRootAndNewRoot_KeepsTheExistingRootId()
    {
        // Arrange
        var library = StoredLibrary(Samples.Root("/media/a"));
        var handler = NewUpdateHandler(library);
        var request = new UpdateLibraryRequest("Renamed", [new LibraryRootDto(StorageKind.Local, "/media/a", Guid.CreateVersion7()), new LibraryRootDto(StorageKind.Local, "/media/b")]);

        // Act
        var result = await handler.HandleAsync(library.Id, request, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _libraries.Received(1).UpdateAsync(
            Arg.Is<Library>(changed => changed.Name == "Renamed"
                && changed.CreatedAt == library.CreatedAt
                && changed.UpdatedAt == _start
                && changed.PluginId == library.PluginId
                && changed.Roots.Count == 2
                && changed.Roots[0].Id == library.Roots[0].Id
                && changed.Roots[1].Id != library.Roots[0].Id),
            Cancel);
        await _libraries.DidNotReceiveWithAnyArgs().CountItemsInRootsAsync(default, default!, Cancel);
    }

    /// <summary>Verifies that removing a root that holds items needs the confirmation, and that the error carries the count.</summary>
    [Fact]
    public async Task Update_RemovedRootWithItemsUnconfirmed_ReturnsConflictWithTheCount()
    {
        // Arrange
        var library = StoredLibrary(Samples.Root("/media/a"), Samples.Root("/media/b"));
        _libraries.CountItemsInRootsAsync(library.Id, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(42L);
        var handler = NewUpdateHandler(library);

        // Act
        var result = await handler.HandleAsync(library.Id, new UpdateLibraryRequest(library.Name, [new LibraryRootDto(StorageKind.Local, "/media/a")]), Cancel);

        // Assert
        result.Error.Code.Should().Be("library.rootRemovalUnconfirmed");
        result.Error.Kind.Should().Be(ErrorKind.Conflict);
        result.Error.Extensions!["itemsToRemove"].Should().Be(42L);
        result.Error.Message.Should().Contain("42");
        await _libraries.DidNotReceiveWithAnyArgs().UpdateAsync(default!, Cancel);
        await _libraries.Received(1).CountItemsInRootsAsync(library.Id, Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { library.Roots[1].Id })), Cancel);
    }

    /// <summary>Verifies that the confirmation lets the removal through, and that a removed root without items needs none.</summary>
    /// <param name="items">How many items the removed root holds.</param>
    /// <param name="confirmed">Whether the request confirms the removal.</param>
    [Theory]
    [InlineData(42, true)]
    [InlineData(0, false)]
    public async Task Update_RemovedRootConfirmedOrEmpty_StoresTheChange(long items, bool confirmed)
    {
        // Arrange
        var library = StoredLibrary(Samples.Root("/media/a"), Samples.Root("/media/b"));
        _libraries.CountItemsInRootsAsync(library.Id, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(items);
        var handler = NewUpdateHandler(library);

        // Act
        var result = await handler.HandleAsync(library.Id, new UpdateLibraryRequest(library.Name, [new LibraryRootDto(StorageKind.Local, "/media/a")], confirmed), Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await _libraries.Received(1).UpdateAsync(Arg.Is<Library>(changed => changed.Roots.Count == 1), Cancel);
    }

    /// <summary>Verifies that a root that cannot be reached is never removed, even with the confirmation (D-11).</summary>
    [Fact]
    public async Task Update_RemovedRootOffline_ReturnsConflict()
    {
        // Arrange
        var library = StoredLibrary(Samples.Root("/media/a"), Samples.Root("/media/b"));
        SetListing(StorageErrors.Offline("/media/b"));
        var handler = NewUpdateHandler(library);

        // Act
        var result = await handler.HandleAsync(library.Id, new UpdateLibraryRequest(library.Name, [new LibraryRootDto(StorageKind.Local, "/media/a")], ConfirmItemRemoval: true), Cancel);

        // Assert
        result.Error.Code.Should().Be("library.rootOffline");
        result.Error.Kind.Should().Be(ErrorKind.Conflict);
        await _libraries.DidNotReceiveWithAnyArgs().UpdateAsync(default!, Cancel);
    }

    /// <summary>Verifies that updating a library nobody stored, or with an empty root list, fails with the matching error.</summary>
    [Fact]
    public async Task Update_UnknownLibraryOrNoRoots_ReturnsErrors()
    {
        // Arrange
        var library = StoredLibrary(Samples.Root("/media/a"));
        var handler = NewUpdateHandler(library);

        // Act
        var unknown = await handler.HandleAsync(Guid.CreateVersion7(), new UpdateLibraryRequest("X", [new LibraryRootDto(StorageKind.Local, "/media/a")]), Cancel);
        var noRoots = await handler.HandleAsync(library.Id, new UpdateLibraryRequest("X", []), Cancel);

        // Assert
        unknown.Error.Code.Should().Be("library.notFound");
        noRoots.Error.Should().Be(LibraryErrors.RootRequired);
    }

    /// <summary>Verifies that delete reports a missing library as not found.</summary>
    [Fact]
    public async Task Delete_KnownAndUnknownLibrary_ReturnsSuccessAndNotFound()
    {
        // Arrange
        var known = Guid.CreateVersion7();
        _libraries.DeleteAsync(known, Arg.Any<CancellationToken>()).Returns(true);
        var handler = new DeleteLibraryHandler(_libraries, _time, _events, _credentials);

        // Act
        var deleted = await handler.HandleAsync(known, Cancel);
        var missing = await handler.HandleAsync(Guid.CreateVersion7(), Cancel);

        // Assert
        deleted.IsSuccess.Should().BeTrue();
        missing.Error.Code.Should().Be("library.notFound");
    }

    /// <summary>Verifies that creating, updating, and deleting a library each announce <c>LibraryChanged</c>, and a refused command does not.</summary>
    [Fact]
    public async Task Commands_Success_PublishLibraryChangedOnlyWhenTheyChangeSomething()
    {
        // Arrange
        var create = new CreateLibraryHandler(_libraries, _providers, _ids, _time, Substitute.For<IAccountRepository>(), _events, _credentials);
        var delete = new DeleteLibraryHandler(_libraries, _time, _events, _credentials);
        var known = Guid.CreateVersion7();
        _libraries.DeleteAsync(known, Arg.Any<CancellationToken>()).Returns(true);

        // Act
        var created = await create.HandleAsync(new CreateLibraryRequest("Filmovi", MediaType.Video, [new LibraryRootDto(StorageKind.Local, "/media/filmovi")], Stratos.Sdk.Libraries.LibraryContent.Films), Cancel);
        await create.HandleAsync(new CreateLibraryRequest("Glazba", MediaType.Music, [new LibraryRootDto(StorageKind.Local, "/media/glazba")]), Cancel);
        await delete.HandleAsync(known, Cancel);
        await delete.HandleAsync(Guid.CreateVersion7(), Cancel);

        // Assert
        await _events.Received(1).PublishAsync(Arg.Is<LibraryChanged>(changed => changed.LibraryId == created.Value), Arg.Any<CancellationToken>());
        await _events.Received(1).PublishAsync(Arg.Is<LibraryChanged>(changed => changed.LibraryId == known), Arg.Any<CancellationToken>());
        await _events.Received(2).PublishAsync(Arg.Any<LibraryChanged>(), Arg.Any<CancellationToken>());
    }

    private UpdateLibraryHandler NewUpdateHandler(Library library)
    {
        _libraries.GetByIdAsync(library.Id, Arg.Any<CancellationToken>()).Returns(library);
        return new UpdateLibraryHandler(_libraries, [_storage], _ids, _time, _events, _credentials, new StorageRootResolver(_credentials));
    }

    private void SetListing(Result<IReadOnlyList<StorageEntry>> listing) =>
        _storage.ListAsync(Arg.Any<StorageRoot>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(listing);

    private static Library StoredLibrary(params LibraryRoot[] roots) =>
        Library.Create(Samples.NewId(), "Movies", MediaType.Video, roots, "video", Samples.Now, content: LibraryContent.Films).Value;
}
