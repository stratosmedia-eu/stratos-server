// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Ids;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Core.Storage.Commands;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Tests.Storage;

/// <summary>Tests for <see cref="TestStorageHandler"/>: "can the server read this location?".</summary>
public sealed class TestStorageHandlerTests
{
    private readonly IStorageProvider _local = CreateProvider(StorageKind.Local);
    private readonly IStorageProvider _smb = CreateProvider(StorageKind.Smb);
    private readonly TestStorageHandler _handler;

    /// <summary>Creates the handler with one substitute provider per kind.</summary>
    public TestStorageHandlerTests() => _handler = new([_local, _smb], new UuidV7Generator(TimeProvider.System));

    /// <summary>Verifies that a location the provider can list is reachable, with the number of entries.</summary>
    [Fact]
    public async Task HandleAsync_ProviderListsTheLocation_ReturnsReachableWithTheEntryCount()
    {
        // Arrange
        var entries = new[] { Entry("Movies"), Entry("Series") };
        _smb.ListAsync(Arg.Any<StorageRoot>(), StoragePath.Root, Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<StorageEntry>>(entries));

        // Act
        var result = await _handler.HandleAsync(new(StorageKind.Smb, "smb://nas/media"), TestContext.Current.CancellationToken);

        // Assert
        result.Value.Should().Be(new StorageTestResponse(Reachable: true, HasCredentials: false, EntryCount: 2));
        WasAsked(_local).Should().BeFalse();
    }

    /// <summary>Verifies that the credentials of the request reach the provider, and that the answer only says that there were some.</summary>
    [Fact]
    public async Task HandleAsync_RequestWithCredentials_PassesThemOnAndReturnsOnlyTheFlag()
    {
        // Arrange
        StorageRoot? seen = null;
        _smb.ListAsync(Arg.Do<StorageRoot>(root => seen = root), StoragePath.Root, Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<StorageEntry>>([]));

        // Act
        var result = await _handler.HandleAsync(
            new(StorageKind.Smb, "smb://nas/media", "reader", "s3cret", "HOME"), TestContext.Current.CancellationToken);

        // Assert
        seen.Should().Be(new StorageRoot(StorageKind.Smb, "smb://nas/media", new StorageCredentials("reader", "s3cret", "HOME")));
        result.Value.Should().Be(new StorageTestResponse(Reachable: true, HasCredentials: true, EntryCount: 0));
    }

    /// <summary>Verifies that a location the provider cannot read is an answer with the reason, not an error of the request.</summary>
    [Fact]
    public async Task HandleAsync_ProviderReportsOffline_ReturnsNotReachableWithCodeAndMessage()
    {
        // Arrange
        var offline = StorageErrors.Offline("The server does not answer on port 445.");
        _smb.ListAsync(Arg.Any<StorageRoot>(), StoragePath.Root, Arg.Any<CancellationToken>())
            .Returns(Result.Failure<IReadOnlyList<StorageEntry>>(offline));

        // Act
        var result = await _handler.HandleAsync(new(StorageKind.Smb, "smb://nas/media", "reader", "s3cret"), TestContext.Current.CancellationToken);

        // Assert
        result.Value.Should().Be(new StorageTestResponse(false, true, ErrorCode: StorageErrors.OfflineCode, Message: offline.Message));
    }

    /// <summary>Verifies that a local folder is checked by the local provider, and that credentials sent with it are not used.</summary>
    [Fact]
    public async Task HandleAsync_LocalLocationWithCredentials_IgnoresTheCredentials()
    {
        // Arrange
        StorageRoot? seen = null;
        _local.ListAsync(Arg.Do<StorageRoot>(root => seen = root), StoragePath.Root, Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<StorageEntry>>([Entry("film.mkv")]));

        // Act
        var result = await _handler.HandleAsync(new(StorageKind.Local, "/media/movies", "reader", "s3cret"), TestContext.Current.CancellationToken);

        // Assert
        seen.Should().Be(new StorageRoot(StorageKind.Local, "/media/movies"));
        result.Value.HasCredentials.Should().BeFalse();
    }

    /// <summary>Verifies that a location that could not be saved as a root is refused before any provider is asked.</summary>
    /// <param name="kind">The kind of the root.</param>
    /// <param name="location">A relative path, a traversal, an address without a share, and one with a password inside.</param>
    /// <param name="expectedCode">The code of the error.</param>
    [Theory]
    [InlineData(StorageKind.Local, "media/movies", "library.rootLocationInvalid")]
    [InlineData(StorageKind.Local, "/media/../etc", "library.rootLocationInvalid")]
    [InlineData(StorageKind.Smb, "smb://nas", "library.rootLocationInvalid")]
    [InlineData(StorageKind.Smb, "smb://reader:s3cret@nas/media", "library.rootLocationHasCredentials")]
    public async Task HandleAsync_LocationNotWellFormed_ReturnsTheLibraryError(StorageKind kind, string location, string expectedCode)
    {
        // Act
        var result = await _handler.HandleAsync(new(kind, location), TestContext.Current.CancellationToken);

        // Assert
        result.Error.Code.Should().Be(expectedCode);
        result.Error.Kind.Should().Be(ErrorKind.Validation);
        result.Error.Message.Should().NotContain("s3cret");
        WasAsked(_smb).Should().BeFalse();
        WasAsked(_local).Should().BeFalse();
    }

    /// <summary>Verifies that a password without a user name, or an oversized value, is a validation error.</summary>
    /// <param name="userName">The user name of the request.</param>
    /// <param name="passwordLength">The length of the password of the request.</param>
    [Theory]
    [InlineData(null, 6)]
    [InlineData("  ", 6)]
    [InlineData("reader", StorageCredentials.MaxLength + 1)]
    public async Task HandleAsync_CredentialsNotWellFormed_ReturnsCredentialsInvalid(string? userName, int passwordLength)
    {
        // Arrange
        var request = new StorageTestRequest(StorageKind.Smb, "smb://nas/media", userName, new string('x', passwordLength));

        // Act
        var result = await _handler.HandleAsync(request, TestContext.Current.CancellationToken);

        // Assert
        result.Error.Should().Be(StorageErrors.CredentialsInvalid);
        WasAsked(_smb).Should().BeFalse();
    }

    /// <summary>Verifies that the form check is the one of <see cref="LibraryRoot"/>, so "test" and "save" agree.</summary>
    [Fact]
    public async Task HandleAsync_LocationWithSurroundingSpaces_TestsTheLocationARootWouldStore()
    {
        // Arrange
        StorageRoot? seen = null;
        _local.ListAsync(Arg.Do<StorageRoot>(root => seen = root), StoragePath.Root, Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<StorageEntry>>([]));

        // Act
        await _handler.HandleAsync(new(StorageKind.Local, "  /media/movies  "), TestContext.Current.CancellationToken);

        // Assert
        seen!.Location.Should().Be("/media/movies");
    }

    private static bool WasAsked(IStorageProvider provider) =>
        provider.ReceivedCalls().Any(call => call.GetMethodInfo().Name == nameof(IStorageProvider.ListAsync));

    private static IStorageProvider CreateProvider(StorageKind kind)
    {
        var provider = Substitute.For<IStorageProvider>();
        provider.Kind.Returns(kind);
        return provider;
    }

    private static StorageEntry Entry(string name) =>
        new(name, IsDirectory: true, Size: 0, new DateTimeOffset(2026, 10, 11, 8, 0, 0, TimeSpan.Zero));
}
