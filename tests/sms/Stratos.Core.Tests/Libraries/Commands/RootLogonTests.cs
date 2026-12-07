// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Logging;
using NSubstitute;
using Stratos.Core.Accounts;
using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Core.Libraries;
using Stratos.Core.Libraries.Commands;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Tests.Libraries.Commands;

/// <summary>Tests the logons of network shares in the library commands and the resolver that reads them back (GAPS #26).</summary>
public sealed class RootLogonTests
{
    private const string Share = "smb://nas/film";

    private readonly ILibraryRepository _libraries = Substitute.For<ILibraryRepository>();
    private readonly IDomainProviderCatalog _providers = Substitute.For<IDomainProviderCatalog>();
    private readonly IStorageProvider _smb = Substitute.For<IStorageProvider>();
    private readonly IEventPublisher _events = Substitute.For<IEventPublisher>();
    private readonly MemoryStore _store = new();
    private readonly FixedTimeProvider _time = new(new DateTimeOffset(2026, 11, 6, 9, 0, 0, TimeSpan.Zero));
    private readonly UuidV7Generator _ids;

    /// <summary>Creates the substitutes: Video has a provider, writes succeed, and the SMB share is online.</summary>
    public RootLogonTests()
    {
        _ids = new(_time);
        _providers.FindProviderId(MediaType.Video).Returns("video");
        _libraries.AddAsync(Arg.Any<Library>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        _libraries.UpdateAsync(Arg.Any<Library>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        _smb.Kind.Returns(StorageKind.Smb);
        _smb.ListAsync(Arg.Any<StorageRoot>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<StorageEntry>>([]));
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that a created SMB root with a logon is saved to the store and gets the reference, and the library keeps no value.</summary>
    [Fact]
    public async Task Create_SmbRootWithLogon_StoresTheSecretAndWritesTheReference()
    {
        // Arrange
        var request = new CreateLibraryRequest("Film", MediaType.Video, [new LibraryRootDto(StorageKind.Smb, Share, Logon: new RootLogonDto("ana", "tajna", "WORK"))], LibraryContent.Films);
        Library? added = null;
        _libraries.AddAsync(Arg.Do<Library>(library => added = library), Arg.Any<CancellationToken>()).Returns(Result.Success());

        // Act
        var result = await NewCreate().HandleAsync(request, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue(result.IsFailure ? result.Error.Code : string.Empty);
        var reference = added!.Roots.Single().CredentialsRef;
        reference.Should().NotBeNull();
        _store.Secrets.Should().ContainKey(reference!).WhoseValue.Should().Be(new StorageCredentials("ana", "tajna", "WORK"));
    }

    /// <summary>Verifies that a create that fails after the logon was saved deletes the logon again.</summary>
    [Fact]
    public async Task Create_RepositoryFails_DeletesTheStoredSecret()
    {
        // Arrange
        _libraries.AddAsync(Arg.Any<Library>(), Arg.Any<CancellationToken>()).Returns(LibraryErrors.NameTaken);
        var request = new CreateLibraryRequest("Film", MediaType.Video, [new LibraryRootDto(StorageKind.Smb, Share, Logon: new RootLogonDto("ana", "tajna"))], LibraryContent.Films);

        // Act
        var result = await NewCreate().HandleAsync(request, Cancel);

        // Assert
        result.IsFailure.Should().BeTrue();
        _store.Secrets.Should().BeEmpty();
    }

    /// <summary>Verifies that a logon without a user name, or with both a logon and a removal, is refused and stores nothing.</summary>
    [Theory]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("ana", true)]
    public async Task Create_InvalidLogon_IsRefusedAndStoresNothing(string userName, bool alsoRemove)
    {
        // Arrange
        var request = new CreateLibraryRequest("Film", MediaType.Video, [new LibraryRootDto(StorageKind.Smb, Share, Logon: new RootLogonDto(userName, "tajna"), RemoveLogon: alsoRemove)], LibraryContent.Films);

        // Act
        var result = await NewCreate().HandleAsync(request, Cancel);

        // Assert
        result.Error.Should().Be(StorageErrors.CredentialsInvalid);
        _store.Secrets.Should().BeEmpty();
        await _libraries.DidNotReceiveWithAnyArgs().AddAsync(default!, Cancel);
    }

    /// <summary>Verifies that a local folder has no logon: one sent along is neither stored nor referenced.</summary>
    [Fact]
    public async Task Create_LocalRootWithLogon_IgnoresIt()
    {
        // Arrange
        var request = new CreateLibraryRequest("Film", MediaType.Video, [new LibraryRootDto(StorageKind.Local, "/media/film", Logon: new RootLogonDto("ana", "tajna"))], LibraryContent.Films);
        Library? added = null;
        _libraries.AddAsync(Arg.Do<Library>(library => added = library), Arg.Any<CancellationToken>()).Returns(Result.Success());

        // Act
        await NewCreate().HandleAsync(request, Cancel);

        // Assert
        added!.Roots.Single().CredentialsRef.Should().BeNull();
        _store.Secrets.Should().BeEmpty();
    }

    /// <summary>Verifies that a new logon replaces the old reference and the old secret is deleted once the change is saved.</summary>
    [Fact]
    public async Task Update_NewLogon_ReplacesTheReferenceAndDeletesTheOldSecret()
    {
        // Arrange
        var (library, oldReference) = await StoredAsync();
        Library? changed = null;
        _libraries.UpdateAsync(Arg.Do<Library>(each => changed = each), Arg.Any<CancellationToken>()).Returns(Result.Success());
        var request = new UpdateLibraryRequest(library.Name, [new LibraryRootDto(StorageKind.Smb, Share, Logon: new RootLogonDto("ben", "nova"))]);

        // Act
        var result = await NewUpdate(library).HandleAsync(library.Id, request, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        var reference = changed!.Roots.Single().CredentialsRef!;
        reference.Should().NotBe(oldReference);
        _store.Secrets.Keys.Should().Equal(reference);
        _store.Secrets[reference].UserName.Should().Be("ben");
    }

    /// <summary>Verifies that an update that names no logon keeps the stored reference and secret.</summary>
    [Fact]
    public async Task Update_NoLogonInRequest_KeepsTheStoredLogon()
    {
        // Arrange
        var (library, oldReference) = await StoredAsync();
        Library? changed = null;
        _libraries.UpdateAsync(Arg.Do<Library>(each => changed = each), Arg.Any<CancellationToken>()).Returns(Result.Success());

        // Act
        var result = await NewUpdate(library).HandleAsync(library.Id, new UpdateLibraryRequest("Renamed", [new LibraryRootDto(StorageKind.Smb, Share)]), Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        changed!.Roots.Single().CredentialsRef.Should().Be(oldReference);
        _store.Secrets.Keys.Should().Equal(oldReference);
    }

    /// <summary>Verifies that RemoveLogon clears the reference and deletes the secret.</summary>
    [Fact]
    public async Task Update_RemoveLogon_ClearsTheReferenceAndDeletesTheSecret()
    {
        // Arrange
        var (library, _) = await StoredAsync();
        Library? changed = null;
        _libraries.UpdateAsync(Arg.Do<Library>(each => changed = each), Arg.Any<CancellationToken>()).Returns(Result.Success());

        // Act
        var result = await NewUpdate(library).HandleAsync(library.Id, new UpdateLibraryRequest(library.Name, [new LibraryRootDto(StorageKind.Smb, Share, RemoveLogon: true)]), Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        changed!.Roots.Single().CredentialsRef.Should().BeNull();
        _store.Secrets.Should().BeEmpty();
    }

    /// <summary>Verifies that an update that fails to save keeps the old secret and leaves no new one behind.</summary>
    [Fact]
    public async Task Update_RepositoryFails_KeepsTheOldSecretAndDeletesTheNewOne()
    {
        // Arrange
        var (library, oldReference) = await StoredAsync();
        _libraries.UpdateAsync(Arg.Any<Library>(), Arg.Any<CancellationToken>()).Returns(LibraryErrors.NameTaken);

        // Act
        var result = await NewUpdate(library).HandleAsync(library.Id, new UpdateLibraryRequest(library.Name, [new LibraryRootDto(StorageKind.Smb, Share, Logon: new RootLogonDto("ben", "nova"))]), Cancel);

        // Assert
        result.IsFailure.Should().BeTrue();
        _store.Secrets.Keys.Should().Equal(oldReference);
    }

    /// <summary>Verifies that removing a root deletes its secret, and a refused removal (not confirmed) keeps it.</summary>
    [Fact]
    public async Task Update_RootRemoved_DeletesItsSecretOnlyWhenTheRemovalIsSaved()
    {
        // Arrange
        var (library, oldReference) = await StoredAsync();
        var other = new LibraryRootDto(StorageKind.Smb, "smb://nas/other");
        _libraries.CountItemsInRootsAsync(library.Id, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(3);
        var handler = NewUpdate(library);

        // Act
        var refused = await handler.HandleAsync(library.Id, new UpdateLibraryRequest(library.Name, [other]), Cancel);
        var keptAfterRefusal = _store.Secrets.ContainsKey(oldReference);
        var accepted = await handler.HandleAsync(library.Id, new UpdateLibraryRequest(library.Name, [other], ConfirmItemRemoval: true), Cancel);

        // Assert
        refused.IsFailure.Should().BeTrue();
        keptAfterRefusal.Should().BeTrue();
        accepted.IsSuccess.Should().BeTrue();
        _store.Secrets.Should().BeEmpty();
    }

    /// <summary>Verifies that deleting a library deletes the logons of its roots.</summary>
    [Fact]
    public async Task Delete_LibraryWithLogon_DeletesTheSecret()
    {
        // Arrange
        var (library, _) = await StoredAsync();
        _libraries.GetByIdAsync(library.Id, Arg.Any<CancellationToken>()).Returns(library);
        _libraries.DeleteAsync(library.Id, Arg.Any<CancellationToken>()).Returns(true);

        // Act
        var result = await new DeleteLibraryHandler(_libraries, _time, _events, _store).HandleAsync(library.Id, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        _store.Secrets.Should().BeEmpty();
    }

    /// <summary>Verifies that a publisher that throws after the library was saved leaves the new logon in place.</summary>
    [Fact]
    public async Task Create_PublisherThrowsAfterSave_KeepsTheSavedSecret()
    {
        // Arrange
        Library? added = null;
        _libraries.AddAsync(Arg.Do<Library>(library => added = library), Arg.Any<CancellationToken>()).Returns(Result.Success());
        _events.PublishAsync(Arg.Any<LibraryChanged>(), Arg.Any<CancellationToken>()).Returns(Task.FromException(new InvalidOperationException("bus down")));
        var request = new CreateLibraryRequest("Film", MediaType.Video, [new LibraryRootDto(StorageKind.Smb, Share, Logon: new RootLogonDto("ana", "tajna"))], LibraryContent.Films);

        // Act
        var act = () => NewCreate().HandleAsync(request, Cancel);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
        _store.Secrets.Keys.Should().Equal(added!.Roots.Single().CredentialsRef!);
    }

    /// <summary>Verifies that a publisher that throws after an update was saved keeps the new logon and still deletes the replaced one.</summary>
    [Fact]
    public async Task Update_PublisherThrowsAfterSave_KeepsTheNewSecretAndDeletesTheOldOne()
    {
        // Arrange
        var (library, oldReference) = await StoredAsync();
        Library? changed = null;
        _libraries.UpdateAsync(Arg.Do<Library>(each => changed = each), Arg.Any<CancellationToken>()).Returns(Result.Success());
        _events.PublishAsync(Arg.Any<LibraryChanged>(), Arg.Any<CancellationToken>()).Returns(Task.FromException(new InvalidOperationException("bus down")));

        // Act
        var act = () => NewUpdate(library).HandleAsync(library.Id, new UpdateLibraryRequest(library.Name, [new LibraryRootDto(StorageKind.Smb, Share, Logon: new RootLogonDto("ben", "nova"))]), Cancel);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
        var reference = changed!.Roots.Single().CredentialsRef!;
        reference.Should().NotBe(oldReference);
        _store.Secrets.Keys.Should().Equal(reference);
    }

    /// <summary>Verifies that deleting a library deletes every secret even when the request is canceled or one file cannot be deleted, and still announces it.</summary>
    [Fact]
    public async Task Delete_CanceledRequestAndFailingFile_StillDeletesTheRestAndPublishes()
    {
        // Arrange
        var first = await _store.SaveAsync(new StorageCredentials("a", "b"), Cancel);
        var second = await _store.SaveAsync(new StorageCredentials("c", "d"), Cancel);
        _store.FailOn = first;
        var roots = new[] { first, second }.Select(reference => LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Smb, $"smb://nas/{reference}").Value with { CredentialsRef = reference }).ToArray();
        var library = Library.Create(Guid.CreateVersion7(), "Film", MediaType.Video, roots, "video", _time.GetUtcNow(), content: LibraryContent.Films).Value;
        _libraries.GetByIdAsync(library.Id, Arg.Any<CancellationToken>()).Returns(library);
        _libraries.DeleteAsync(library.Id, Arg.Any<CancellationToken>()).Returns(true);
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();

        // Act
        var logger = new ListLogger();
        var result = await new DeleteLibraryHandler(_libraries, _time, _events, _store, logger).HandleAsync(library.Id, canceled.Token);

        // Assert
        result.IsSuccess.Should().BeTrue();
        _store.Secrets.Keys.Should().Equal(first);
        logger.Entries.Should().ContainSingle().Which.Should().Contain(first).And.NotContain("locked");
        await _events.Received(1).PublishAsync(Arg.Is<LibraryChanged>(each => each.LibraryId == library.Id), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that control characters in a user name or domain are refused (the password is left alone).</summary>
    [Theory]
    [InlineData("ana\nroot", null)]
    [InlineData("ana\0", null)]
    [InlineData("ana", "WORK\r")]
    public async Task Create_ControlCharactersInUserNameOrDomain_AreRefused(string userName, string? domain)
    {
        // Arrange
        var request = new CreateLibraryRequest("Film", MediaType.Video, [new LibraryRootDto(StorageKind.Smb, Share, Logon: new RootLogonDto(userName, "pa\tss", domain))], LibraryContent.Films);

        // Act
        var result = await NewCreate().HandleAsync(request, Cancel);

        // Assert
        result.Error.Should().Be(StorageErrors.CredentialsInvalid);
        _store.Secrets.Should().BeEmpty();
    }

    /// <summary>Verifies that the connection test refuses control characters in the user name too, and accepts a password with a tab.</summary>
    [Fact]
    public async Task TestStorage_ControlCharacterInUserName_IsRefused()
    {
        // Arrange
        var handler = new Stratos.Core.Storage.Commands.TestStorageHandler([_smb], _ids);

        // Act
        var bad = await handler.HandleAsync(new StorageTestRequest(StorageKind.Smb, Share, "ana\n", "x"), Cancel);
        var good = await handler.HandleAsync(new StorageTestRequest(StorageKind.Smb, Share, "ana", "p\tw"), Cancel);

        // Assert
        bad.Error.Should().Be(StorageErrors.CredentialsInvalid);
        good.IsSuccess.Should().BeTrue();
    }

    /// <summary>Verifies that the resolver hands over the stored logon, and none for a root without a reference or a wrong one.</summary>
    [Fact]
    public async Task Resolver_RootWithReference_ReturnsTheLogonAndAWrongReferenceReadsAsNone()
    {
        // Arrange
        var (library, reference) = await StoredAsync();
        var root = library.Roots.Single();
        var resolver = new StorageRootResolver(_store);

        // Act
        var with = await resolver.ResolveAsync(root, Cancel);
        var wrong = await resolver.ResolveAsync(root with { CredentialsRef = "no-such-reference" }, Cancel);
        var none = await resolver.ResolveAsync(root with { CredentialsRef = null }, Cancel);

        // Assert
        with.Credentials.Should().Be(_store.Secrets[reference]);
        with.Location.Should().Be(Share);
        wrong.Credentials.Should().BeNull();
        none.Credentials.Should().BeNull();
    }

    /// <summary>Verifies that two updates of one library at the same time run one after the other, so neither writes back an old reference.</summary>
    [Fact]
    public async Task Update_TwoAtOnce_RunOneAfterTheOther()
    {
        // Arrange
        var (library, _) = await StoredAsync();
        var active = 0;
        var most = 0;
        _libraries.UpdateAsync(Arg.Any<Library>(), Arg.Any<CancellationToken>()).Returns(async _ =>
        {
            most = Math.Max(most, Interlocked.Increment(ref active));
            await Task.Delay(50, Cancel);
            Interlocked.Decrement(ref active);
            return Result.Success();
        });
        var handler = NewUpdate(library);
        var request = new UpdateLibraryRequest(library.Name, [new LibraryRootDto(StorageKind.Smb, Share)]);

        // Act
        var results = await Task.WhenAll(handler.HandleAsync(library.Id, request, Cancel), handler.HandleAsync(library.Id, request, Cancel));

        // Assert
        results.Should().OnlyContain(each => each.IsSuccess);
        most.Should().Be(1);
    }

    private sealed class ListLogger : ILogger<DeleteLibraryHandler>
    {
        public List<string> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add(formatter(state, exception));
    }

    private CreateLibraryHandler NewCreate() =>
        new(_libraries, _providers, _ids, _time, Substitute.For<IAccountRepository>(), _events, _store);

    private UpdateLibraryHandler NewUpdate(Library library)
    {
        _libraries.GetByIdAsync(library.Id, Arg.Any<CancellationToken>()).Returns(library);
        return new UpdateLibraryHandler(_libraries, [_smb], _ids, _time, _events, _store, new StorageRootResolver(_store));
    }

    private async Task<(Library Library, string Reference)> StoredAsync()
    {
        var reference = await _store.SaveAsync(new StorageCredentials("ana", "tajna"), Cancel);
        var root = LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Smb, Share).Value with { CredentialsRef = reference };
        var library = Library.Create(Guid.CreateVersion7(), "Film", MediaType.Video, [root], "video", _time.GetUtcNow(), content: LibraryContent.Films).Value;
        return (library, reference);
    }

    private sealed class MemoryStore : IStorageCredentialStore
    {
        public Dictionary<string, StorageCredentials> Secrets { get; } = [];

        public string? FailOn { get; set; }

        public Task<string> SaveAsync(StorageCredentials credentials, CancellationToken cancellationToken = default)
        {
            var reference = Guid.CreateVersion7().ToString("N");
            Secrets[reference] = credentials;
            return Task.FromResult(reference);
        }

        public Task<StorageCredentials?> FindAsync(string reference, CancellationToken cancellationToken = default) =>
            Task.FromResult(Secrets.GetValueOrDefault(reference));

        public Task<bool> DeleteAsync(string reference, CancellationToken cancellationToken = default) =>
            reference == FailOn ? throw new IOException("locked") : Task.FromResult(Secrets.Remove(reference));
    }
}
