// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Accounts;
using Stratos.Core.Ids;
using Stratos.Core.Events;
using Stratos.Core.Libraries;
using Stratos.Core.Libraries.Commands;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Tests.Libraries.Commands;

/// <summary>
/// Tests the home-video rules of the library commands (HOMEVID-01): an owner exactly for home videos, no change of
/// content to or from them, and sharing only by the owning account.
/// </summary>
public sealed class HomeVideoLibraryTests
{
    private readonly ILibraryRepository _libraries = Substitute.For<ILibraryRepository>();
    private readonly IDomainProviderCatalog _providers = Substitute.For<IDomainProviderCatalog>();
    private readonly IAccountRepository _accounts = Substitute.For<IAccountRepository>();
    private readonly ILibraryShareStore _shares = Substitute.For<ILibraryShareStore>();
    private readonly IStorageProvider _storage = Substitute.For<IStorageProvider>();
    private readonly Account _owner = NewAccount("owner@example.com");
    private readonly Account _friend = NewAccount("friend@example.com");

    /// <summary>Initializes a new instance of the <see cref="HomeVideoLibraryTests"/> class.</summary>
    public HomeVideoLibraryTests()
    {
        _providers.FindProviderId(MediaType.Video).Returns("video");
        _libraries.AddAsync(Arg.Any<Library>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        _libraries.UpdateAsync(Arg.Any<Library>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        _accounts.GetByIdAsync(_owner.Id, Arg.Any<CancellationToken>()).Returns(_owner);
        _accounts.GetByIdAsync(_friend.Id, Arg.Any<CancellationToken>()).Returns(_friend);
        _storage.Kind.Returns(StorageKind.Local);
        _storage.ListAsync(Arg.Any<StorageRoot>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<StorageEntry>>([]));
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that a home-video library belongs to the creating admin's account, or to the account the request names.</summary>
    [Fact]
    public async Task Create_HomeVideos_IsOwnedByTheCallerOrTheNamedAccount()
    {
        // Act
        var byCaller = await Create().HandleAsync(Request(), _owner.Id, Cancel);
        var named = await Create().HandleAsync(Request() with { Name = "Ljeto", OwnerAccountId = _friend.Id }, _owner.Id, Cancel);

        // Assert
        byCaller.IsSuccess.Should().BeTrue();
        named.IsSuccess.Should().BeTrue();
        await _libraries.Received(1).AddAsync(Arg.Is<Library>(library => library.IsPrivate && library.OwnerAccountId == _owner.Id), Arg.Any<CancellationToken>());
        await _libraries.Received(1).AddAsync(Arg.Is<Library>(library => library.OwnerAccountId == _friend.Id), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies the refused combinations: no owner, an unknown owner, an owner on another content.</summary>
    /// <param name="scenario">What is wrong.</param>
    /// <param name="code">The expected error code.</param>
    [Theory]
    [InlineData("noOwner", "library.ownerInvalid")]
    [InlineData("unknownOwner", "library.shareAccountNotFound")]
    [InlineData("ownerOnFilms", "library.ownerInvalid")]
    [InlineData("homeVideosOfMusic", "library.contentInvalid")]
    public async Task Create_Invalid_IsRefused(string scenario, string code)
    {
        // Arrange
        _providers.FindProviderId(MediaType.Music).Returns("music");
        var request = scenario switch
        {
            "noOwner" => Request(),
            "unknownOwner" => Request() with { OwnerAccountId = Guid.CreateVersion7() },
            "ownerOnFilms" => Request() with { Content = LibraryContent.Films, OwnerAccountId = _owner.Id },
            _ => Request() with { MediaType = MediaType.Music },
        };

        // Act
        var created = await Create().HandleAsync(request, scenario == "noOwner" ? null : _owner.Id, Cancel);

        // Assert
        created.Error.Code.Should().Be(code);
        await _libraries.DidNotReceive().AddAsync(Arg.Any<Library>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that a library can neither become nor stop being a home-video library.</summary>
    /// <param name="from">The content it has.</param>
    /// <param name="to">The content asked for.</param>
    [Theory]
    [InlineData(LibraryContent.Films, LibraryContent.HomeVideos)]
    [InlineData(LibraryContent.HomeVideos, LibraryContent.Films)]
    public async Task Update_ContentToOrFromHomeVideos_IsLocked(LibraryContent from, LibraryContent to)
    {
        // Arrange
        var library = Stored(from);

        // Act
        var updated = await Update(library).HandleAsync(library.Id, new UpdateLibraryRequest(library.Name, [new LibraryRootDto(StorageKind.Local, library.Roots[0].Location)], Content: to), Cancel);

        // Assert
        updated.Error.Code.Should().Be("library.contentLocked");
    }

    /// <summary>Verifies that a home-video library keeps its owner through a rename.</summary>
    [Fact]
    public async Task Update_RenameHomeVideos_KeepsTheOwner()
    {
        // Arrange
        var library = Stored(LibraryContent.HomeVideos);

        // Act
        var updated = await Update(library).HandleAsync(library.Id, new UpdateLibraryRequest("Obitelj", [new LibraryRootDto(StorageKind.Local, library.Roots[0].Location)]), Cancel);

        // Assert
        updated.IsSuccess.Should().BeTrue();
        await _libraries.Received(1).UpdateAsync(Arg.Is<Library>(changed => changed.Name == "Obitelj" && changed.OwnerAccountId == _owner.Id), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that the owner shares with chosen accounts (itself left out), and nobody else may.</summary>
    [Fact]
    public async Task SetShares_Owner_ReplacesAndOthersAreRefused()
    {
        // Arrange
        var library = Stored(LibraryContent.HomeVideos);
        var films = Stored(LibraryContent.Films);
        var handler = new SetLibrarySharesHandler(_libraries, _accounts, _shares);

        // Act
        var shared = await handler.HandleAsync(library.Id, [_friend.Id, _owner.Id, _friend.Id], _owner.Id, Cancel);
        var byFriend = await handler.HandleAsync(library.Id, [_friend.Id], _friend.Id, Cancel);
        var unknown = await handler.HandleAsync(library.Id, [Guid.CreateVersion7()], _owner.Id, Cancel);
        var notHome = await handler.HandleAsync(films.Id, [_friend.Id], _owner.Id, Cancel);
        var missing = await handler.HandleAsync(Guid.CreateVersion7(), [], _owner.Id, Cancel);

        // Assert
        shared.IsSuccess.Should().BeTrue();
        await _shares.Received(1).ReplaceAsync(library.Id, Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { _friend.Id })), Arg.Any<CancellationToken>());
        byFriend.Error.Code.Should().Be("library.notFound");
        unknown.Error.Code.Should().Be("library.shareAccountNotFound");
        notHome.Error.Code.Should().Be("library.notFound");
        missing.Error.Code.Should().Be("library.notFound");
        await _shares.Received(1).ReplaceAsync(Arg.Any<Guid>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Verifies that no other library may take a home-video library's folder, the folder above it, or one inside it, and
    /// that a new home-video library may not take another library's folder; unrelated folders still overlap freely.
    /// </summary>
    [Fact]
    public async Task Create_RootOverlapsHomeVideos_IsRefused()
    {
        // Arrange
        var home = Stored(LibraryContent.HomeVideos);
        var films = Stored(LibraryContent.Films);
        _libraries.ListAsync(Arg.Any<CancellationToken>()).Returns([home, films]);
        var homeRoot = home.Roots[0].Location;
        var filmsRoot = films.Roots[0].Location;
        CreateLibraryRequest Films(string name, string location) => new(name, MediaType.Video, [new LibraryRootDto(StorageKind.Local, location)], LibraryContent.Films);

        // Act
        var same = await Create().HandleAsync(Films("Isto", homeRoot), _owner.Id, Cancel);
        var inside = await Create().HandleAsync(Films("Unutra", $"{homeRoot}/2024"), _owner.Id, Cancel);
        var around = await Create().HandleAsync(Films("Sve", "/media"), _owner.Id, Cancel);
        var privateOverFilms = await Create().HandleAsync(Request() with { Roots = [new LibraryRootDto(StorageKind.Local, filmsRoot)] }, _owner.Id, Cancel);
        var filmsTwice = await Create().HandleAsync(Films("Opet filmovi", filmsRoot), _owner.Id, Cancel);

        // Assert
        same.Error.Code.Should().Be("library.rootPrivate");
        inside.Error.Code.Should().Be("library.rootPrivate");
        around.Error.Code.Should().Be("library.rootPrivate");
        privateOverFilms.Error.Code.Should().Be("library.rootPrivate");
        filmsTwice.IsSuccess.Should().BeTrue();
    }

    private static CreateLibraryRequest Request() =>
        new("Kućni videi", MediaType.Video, [new LibraryRootDto(StorageKind.Local, "/media/home")], LibraryContent.HomeVideos);

    private static Account NewAccount(string email) =>
        Account.Create(Samples.NewId(), email, "hash", false, 2, null, [Samples.Profile()], Samples.Now).Value;

    private CreateLibraryHandler Create() => new(_libraries, _providers, new UuidV7Generator(TimeProvider.System), TimeProvider.System, _accounts, Substitute.For<IEventPublisher>(), Substitute.For<IStorageCredentialStore>());

    private UpdateLibraryHandler Update(Library library)
    {
        _libraries.GetByIdAsync(library.Id, Arg.Any<CancellationToken>()).Returns(library);
        return new UpdateLibraryHandler(_libraries, [_storage], new UuidV7Generator(TimeProvider.System), TimeProvider.System, Substitute.For<IEventPublisher>(), Substitute.For<IStorageCredentialStore>(), new StorageRootResolver(Substitute.For<IStorageCredentialStore>()));
    }

    private Library Stored(LibraryContent content)
    {
        var library = Library.Create(
            Samples.NewId(), $"Library {Guid.CreateVersion7():N}", MediaType.Video, [Samples.Root($"/media/{Guid.CreateVersion7():N}")], "video", Samples.Now,
            content: content, ownerAccountId: content == LibraryContent.HomeVideos ? _owner.Id : null).Value;
        _libraries.GetByIdAsync(library.Id, Arg.Any<CancellationToken>()).Returns(library);
        return library;
    }
}
