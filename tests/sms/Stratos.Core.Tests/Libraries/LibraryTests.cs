// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Tests.Libraries;

/// <summary>Tests for the rules of <see cref="Library"/>.</summary>
public sealed class LibraryTests
{
    private const string PluginId = "stratos.video";

    /// <summary>Verifies that a valid library keeps its values, trims its name, and starts with equal timestamps.</summary>
    [Fact]
    public void Create_ValidValues_ReturnsLibrary()
    {
        // Arrange
        var id = Samples.NewId();
        LibraryRoot[] roots = [Samples.Root("/media/movies"), Samples.Root("/media/more")];

        // Act
        var library = Library.Create(id, "  Movies ", MediaType.Video, roots, PluginId, Samples.Now, content: LibraryContent.Films).Value;

        // Assert
        library.Id.Should().Be(id);
        library.Name.Should().Be("Movies");
        library.MediaType.Should().Be(MediaType.Video);
        library.Roots.Should().Equal(roots);
        library.PluginId.Should().Be(PluginId);
        library.CreatedAt.Should().Be(Samples.Now);
        library.UpdatedAt.Should().Be(Samples.Now);
    }

    /// <summary>Verifies that a video library keeps its required Films or Series content.</summary>
    /// <param name="content">The content to give the library.</param>
    [Theory]
    [InlineData(LibraryContent.Films)]
    [InlineData(LibraryContent.Series)]
    public void Create_VideoLibraryWithContent_KeepsIt(LibraryContent content)
    {
        // Act
        var library = Library.Create(Samples.NewId(), "Movies", MediaType.Video, [Samples.Root()], PluginId, Samples.Now, content: content).Value;
        // Assert
        library.Content.Should().Be(content);
    }

    /// <summary>Verifies that a video library cannot be created without a content selection.</summary>
    [Fact]
    public void Create_VideoLibraryWithoutContent_ReturnsContentRequired()
    {
        // Act
        var result = Library.Create(Samples.NewId(), "Movies", MediaType.Video, [Samples.Root()], PluginId, Samples.Now);

        // Assert
        result.Error.Should().Be(LibraryErrors.ContentRequired);
    }

    /// <summary>Verifies that only a video library can be films or series, and that an unknown content is refused.</summary>
    /// <param name="mediaType">The media type.</param>
    /// <param name="content">The content.</param>
    [Theory]
    [InlineData(MediaType.Music, LibraryContent.Films)]
    [InlineData(MediaType.Comic, LibraryContent.Series)]
    [InlineData(MediaType.Video, (LibraryContent)42)]
    public void Create_ContentThatDoesNotFit_ReturnsContentInvalid(MediaType mediaType, LibraryContent content)
    {
        // Act
        var result = Library.Create(Samples.NewId(), "Library", mediaType, [Samples.Root()], PluginId, Samples.Now, content: content);

        // Assert
        result.Error.Should().Be(LibraryErrors.ContentInvalid);
    }

    /// <summary>Verifies that timestamps are stored in UTC whatever offset they arrive with.</summary>
    [Fact]
    public void Create_TimestampsWithOffset_StoresUtc()
    {
        // Arrange
        var created = new DateTimeOffset(2026, 10, 10, 14, 0, 0, TimeSpan.FromHours(2));

        // Act
        var library = Create(createdAt: created, updatedAt: created.AddHours(1)).Value;

        // Assert
        library.CreatedAt.Offset.Should().Be(TimeSpan.Zero);
        library.CreatedAt.Should().Be(created);
        library.UpdatedAt.Offset.Should().Be(TimeSpan.Zero);
        library.UpdatedAt.Should().Be(created.AddHours(1));
    }

    /// <summary>Verifies that a library needs a real name.</summary>
    /// <param name="name">A missing, blank, or malformed name.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Mov\ties")]
    public void Create_InvalidName_ReturnsNameInvalid(string? name)
    {
        // Act
        var result = Create(name: name);

        // Assert
        result.Error.Should().Be(LibraryErrors.NameInvalid);
        result.Error.Kind.Should().Be(ErrorKind.Validation);
    }

    /// <summary>Verifies the length limit of a name: the limit itself passes, one more fails.</summary>
    [Fact]
    public void Create_NameAtAndOverLimit_AcceptsOnlyTheLimit()
    {
        // Act
        var atLimit = Create(name: new string('a', Library.MaxNameLength));
        var overLimit = Create(name: new string('a', Library.MaxNameLength + 1));

        // Assert
        atLimit.IsSuccess.Should().BeTrue();
        overLimit.Error.Should().Be(LibraryErrors.NameInvalid);
    }

    /// <summary>Verifies that a library needs the identifier of the plugin that handles it.</summary>
    /// <param name="pluginId">A missing, blank, or malformed plugin identifier.</param>
    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("stratos video")]
    public void Create_InvalidPluginId_ReturnsPluginIdInvalid(string? pluginId)
    {
        // Act
        var result = Create(pluginId: pluginId);

        // Assert
        result.Error.Should().Be(LibraryErrors.PluginIdInvalid);
    }

    /// <summary>Verifies that a library without roots is rejected.</summary>
    [Fact]
    public void Create_NoRoots_ReturnsRootRequired()
    {
        // Act
        var missing = Library.Create(Samples.NewId(), "Movies", MediaType.Video, null, PluginId, Samples.Now, content: LibraryContent.Films);
        var empty = Library.Create(Samples.NewId(), "Movies", MediaType.Video, [], PluginId, Samples.Now, content: LibraryContent.Films);

        // Assert
        missing.Error.Should().Be(LibraryErrors.RootRequired);
        empty.Error.Should().Be(LibraryErrors.RootRequired);
    }

    /// <summary>Verifies that the same location cannot be listed twice, even under different root identifiers.</summary>
    [Fact]
    public void Create_SameLocationTwice_ReturnsRootDuplicate()
    {
        // Act
        var result = Create(roots: [Samples.Root("/media/movies"), Samples.Root("/media/movies")]);

        // Assert
        result.Error.Should().Be(LibraryErrors.RootDuplicate);
    }

    /// <summary>Verifies that two spellings of one place are one root (LIB-02.1).</summary>
    /// <param name="first">One spelling.</param>
    /// <param name="second">Another spelling of the same place.</param>
    [Theory]
    [InlineData("/media/movies", "/media//movies/")]
    [InlineData(@"D:\Media", "d:/media/")]
    public void Create_SamePlaceSpelledTwice_ReturnsRootDuplicate(string first, string second)
    {
        // Act
        var result = Create(roots: [Samples.Root(first), Samples.Root(second)]);

        // Assert
        result.Error.Should().Be(LibraryErrors.RootDuplicate);
    }

    /// <summary>Verifies that a root inside another root of the same library is refused, in either order (LIB-02.1).</summary>
    /// <param name="first">The first root.</param>
    /// <param name="second">The second root.</param>
    [Theory]
    [InlineData("/media", "/media/movies")]
    [InlineData("/media/movies", "/media")]
    [InlineData(@"D:\Media", @"d:\media\Movies")]
    public void Create_NestedRoots_ReturnsRootNested(string first, string second)
    {
        // Act
        var result = Create(roots: [Samples.Root(first), Samples.Root(second)]);

        // Assert
        result.Error.Should().Be(LibraryErrors.RootNested);
    }

    /// <summary>Verifies that roots that only share a prefix are not nested.</summary>
    [Fact]
    public void Create_SiblingsSharingAPrefix_ReturnsLibrary()
    {
        // Act
        var result = Create(roots: [Samples.Root("/media/movies"), Samples.Root("/media/movies-4k")]);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    /// <summary>Verifies that SMB roots compare without case, as the shares do.</summary>
    [Fact]
    public void Create_SmbRootsDifferingInCase_ReturnsRootDuplicate()
    {
        // Arrange
        var first = LibraryRoot.Create(Samples.NewId(), StorageKind.Smb, "smb://nas/Media").Value;
        var second = LibraryRoot.Create(Samples.NewId(), StorageKind.Smb, "smb://NAS/media/").Value;

        // Act
        var result = Create(roots: [first, second]);

        // Assert
        result.Error.Should().Be(LibraryErrors.RootDuplicate);
    }

    /// <summary>Verifies that two roots cannot share an identifier.</summary>
    [Fact]
    public void Create_SameRootIdTwice_ReturnsRootDuplicate()
    {
        // Arrange
        var id = Samples.NewId();
        var first = LibraryRoot.Create(id, StorageKind.Local, "/media/a").Value;
        var second = LibraryRoot.Create(id, StorageKind.Local, "/media/b").Value;

        // Act
        var result = Create(roots: [first, second]);

        // Assert
        result.Error.Should().Be(LibraryErrors.RootDuplicate);
    }

    /// <summary>Verifies that the list of roots cannot be changed through the array it was created from.</summary>
    [Fact]
    public void Create_RootsArrayChangedAfterwards_KeepsItsOwnCopy()
    {
        // Arrange
        var original = Samples.Root("/media/movies");
        LibraryRoot[] roots = [original];
        var library = Create(roots: roots).Value;

        // Act
        roots[0] = Samples.Root("/somewhere/else");

        // Assert
        library.Roots.Should().Equal(original);
    }

    /// <summary>Verifies that values only the server supplies are checked with exceptions.</summary>
    [Fact]
    public void Create_ServerSuppliedValuesInvalid_Throws()
    {
        // Act
        var emptyId = () => Library.Create(Guid.Empty, "Movies", MediaType.Video, [Samples.Root()], PluginId, Samples.Now, content: LibraryContent.Films);
        var badType = () => Library.Create(Samples.NewId(), "Movies", (MediaType)99, [Samples.Root()], PluginId, Samples.Now);
        var updatedBeforeCreated = () => Create(updatedAt: Samples.Now.AddSeconds(-1));

        // Assert
        emptyId.Should().Throw<ArgumentException>().WithParameterName("id");
        badType.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("mediaType");
        updatedBeforeCreated.Should().Throw<ArgumentException>().WithParameterName("updatedAt");
    }

    private static Result<Library> Create(
        string? name = "Movies",
        IEnumerable<LibraryRoot>? roots = null,
        string? pluginId = PluginId,
        DateTimeOffset? createdAt = null,
        DateTimeOffset? updatedAt = null) =>
        Library.Create(Samples.NewId(), name, MediaType.Video, roots ?? [Samples.Root()], pluginId, createdAt ?? Samples.Now, updatedAt, LibraryContent.Films);
}
