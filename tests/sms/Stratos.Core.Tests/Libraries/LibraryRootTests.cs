// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Libraries;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Tests.Libraries;

/// <summary>Tests for the rules of <see cref="LibraryRoot"/>.</summary>
public sealed class LibraryRootTests
{
    /// <summary>Verifies that absolute local paths in Unix, drive, and UNC form are accepted, trimmed, and normalized.</summary>
    /// <param name="location">An absolute local path.</param>
    /// <param name="expected">The normal form that is stored.</param>
    [Theory]
    [InlineData("/media/movies", "/media/movies")]
    [InlineData("  /media/movies  ", "/media/movies")]
    [InlineData(@"D:\Media\Movies", @"D:\Media\Movies")]
    [InlineData("D:/Media/Movies", @"D:\Media\Movies")]
    [InlineData(@"\\nas\media\movies", @"\\nas\media\movies")]
    public void Create_AbsoluteLocalPath_ReturnsRoot(string location, string expected)
    {
        // Arrange
        var id = Samples.NewId();

        // Act
        var result = LibraryRoot.Create(id, StorageKind.Local, location);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Id.Should().Be(id);
        result.Value.Kind.Should().Be(StorageKind.Local);
        result.Value.Location.Should().Be(expected);
    }

    /// <summary>Verifies that a local location must be an absolute path without parent segments or control characters.</summary>
    /// <param name="location">A missing, relative, traversing, or malformed location.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("media/movies")]
    [InlineData("D:")]
    [InlineData("D:Media")]
    [InlineData("/media/../etc")]
    [InlineData(@"D:\Media\..\Windows")]
    [InlineData("/media/mov\nies")]
    public void Create_InvalidLocalLocation_ReturnsRootLocationInvalid(string? location)
    {
        // Act
        var result = LibraryRoot.Create(Samples.NewId(), StorageKind.Local, location);

        // Assert
        result.Error.Should().Be(LibraryErrors.RootLocationInvalid(StorageKind.Local));
    }

    /// <summary>Verifies that a location longer than the limit is rejected.</summary>
    [Fact]
    public void Create_LocationTooLong_ReturnsRootLocationInvalid()
    {
        // Arrange
        var location = "/" + new string('a', LibraryRoot.MaxLocationLength);

        // Act
        var result = LibraryRoot.Create(Samples.NewId(), StorageKind.Local, location);

        // Assert
        result.Error.Code.Should().Be("library.rootLocationInvalid");
    }

    /// <summary>Verifies that an SMB URL with host and share is accepted.</summary>
    /// <param name="location">An SMB URL.</param>
    /// <param name="expected">The normal form that is stored.</param>
    [Theory]
    [InlineData("smb://nas/media", "smb://nas/media")]
    [InlineData("smb://nas.local/media/movies", "smb://nas.local/media/movies")]
    [InlineData("smb://192.168.1.10:445/media", "smb://192.168.1.10/media")]
    public void Create_SmbUrlWithShare_ReturnsRoot(string location, string expected)
    {
        // Act
        var result = LibraryRoot.Create(Samples.NewId(), StorageKind.Smb, location);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Kind.Should().Be(StorageKind.Smb);
        result.Value.Location.Should().Be(expected);
    }

    /// <summary>Verifies that an SMB location must be an smb:// URL with a host and a share and nothing else.</summary>
    /// <param name="location">A location that is not a clean SMB URL.</param>
    [Theory]
    [InlineData("/media/movies")]
    [InlineData("nas/media")]
    [InlineData("http://nas/media")]
    [InlineData("smb://nas")]
    [InlineData("smb://nas/")]
    [InlineData("smb:///media")]
    [InlineData("smb://nas/media?x=1")]
    [InlineData("smb://nas/media#part")]
    [InlineData("smb://nas/media/../other")]
    public void Create_InvalidSmbLocation_ReturnsRootLocationInvalid(string location)
    {
        // Act
        var result = LibraryRoot.Create(Samples.NewId(), StorageKind.Smb, location);

        // Assert
        result.Error.Should().Be(LibraryErrors.RootLocationInvalid(StorageKind.Smb));
    }

    /// <summary>Verifies that credentials never end up in a stored location (DECISIONS.md D-11).</summary>
    /// <param name="location">An SMB URL that carries a user name or a password.</param>
    [Theory]
    [InlineData("smb://user@nas/media")]
    [InlineData("smb://user:secret@nas/media")]
    public void Create_SmbUrlWithCredentials_ReturnsRootLocationHasCredentials(string location)
    {
        // Act
        var result = LibraryRoot.Create(Samples.NewId(), StorageKind.Smb, location);

        // Assert
        result.Error.Should().Be(LibraryErrors.RootLocationHasCredentials);
    }

    /// <summary>Verifies that values only the server supplies are checked with exceptions.</summary>
    [Fact]
    public void Create_EmptyIdOrUndefinedKind_Throws()
    {
        // Act
        var emptyId = () => LibraryRoot.Create(Guid.Empty, StorageKind.Local, "/media");
        var badKind = () => LibraryRoot.Create(Samples.NewId(), (StorageKind)99, "/media");

        // Assert
        emptyId.Should().Throw<ArgumentException>().WithParameterName("id");
        badKind.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("kind");
    }

    /// <summary>Verifies that roots compare by identifier, kind, and location.</summary>
    [Fact]
    public void Equals_SameContent_IsEqual()
    {
        // Arrange
        var id = Samples.NewId();

        // Act
        var first = LibraryRoot.Create(id, StorageKind.Local, "/media").Value;
        var second = LibraryRoot.Create(id, StorageKind.Local, "/media").Value;

        // Assert
        first.Should().Be(second);
        first.Should().NotBe(Samples.Root("/media"));
    }
}
