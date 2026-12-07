// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Items;

namespace Stratos.Plugin.Abstractions.Tests.Scanning;

/// <summary>Tests the data types of the scanning contract.</summary>
public sealed class ScanningTypesTests
{
    /// <summary>Verifies that the name of an entry is the last segment of its path.</summary>
    /// <param name="path">The path relative to the root.</param>
    /// <param name="expectedName">The file or folder name.</param>
    [Theory]
    [InlineData("Dune (2021)/Dune (2021).mkv", "Dune (2021).mkv")]
    [InlineData("Dune (2021)", "Dune (2021)")]
    [InlineData("a/b/c.mkv", "c.mkv")]
    public void ScanEntry_Name_IsTheLastSegment(string path, string expectedName)
    {
        // Act
        var entry = new ScanEntry(path, isDirectory: false, sizeBytes: 10);

        // Assert
        entry.Name.Should().Be(expectedName);
        entry.Path.Should().Be(path);
        entry.SizeBytes.Should().Be(10);
    }

    /// <summary>Verifies that an entry rejects an empty or absolute path and a negative size.</summary>
    [Fact]
    public void ScanEntry_InvalidValues_Throw()
    {
        // Act
        var empty = () => new ScanEntry(string.Empty, isDirectory: true);
        var absolute = () => new ScanEntry("/media/Dune.mkv", isDirectory: false);
        var negative = () => new ScanEntry("Dune.mkv", isDirectory: false, sizeBytes: -1);

        // Assert
        empty.Should().Throw<ArgumentException>().WithParameterName("path");
        absolute.Should().Throw<ArgumentException>().WithParameterName("path");
        negative.Should().Throw<ArgumentException>().WithParameterName("sizeBytes");
    }

    /// <summary>Verifies that the default decision leaves an entry out of the library.</summary>
    [Fact]
    public void ScanDecision_Default_IsSkip()
    {
        // Assert
        default(ScanDecision).Should().Be(ScanDecision.Skip);
    }

    /// <summary>Verifies that an identity trims its title and starts without optional values.</summary>
    [Fact]
    public void ItemIdentity_ValidValues_KeepsThem()
    {
        // Act
        var identity = new ItemIdentity(ItemKind.Movie, "  Dune ");

        // Assert
        identity.Title.Should().Be("Dune");
        identity.Kind.Should().Be(ItemKind.Movie);
        identity.ExternalIds.Should().Be(ExternalIdsDto.Empty);
        identity.Parent.Should().BeNull();
        identity.Year.Should().BeNull();
        identity.IndexNumber.Should().BeNull();
        identity.IndexNumberEnd.Should().BeNull();
    }

    /// <summary>Verifies that identities compare by value, including external IDs and parents.</summary>
    [Fact]
    public void ItemIdentity_SameValues_AreEqual()
    {
        // Arrange
        static ItemIdentity Episode() => new(ItemKind.Episode, "Half Loop")
        {
            IndexNumber = 2,
            IndexNumberEnd = 3,
            ExternalIds = new ExternalIdsDto([new(ExternalIdProviders.Tmdb, "1")]),
            Parent = new ItemIdentity(ItemKind.Season, "Season 1") { IndexNumber = 1, Parent = new ItemIdentity(ItemKind.Series, "Severance") { Year = 2022 } },
        };

        // Assert
        Episode().Should().Be(Episode());
        Episode().Should().NotBe(Episode() with { IndexNumber = 4 });
    }

    /// <summary>Verifies that an identity needs a known kind and a real title.</summary>
    [Fact]
    public void ItemIdentity_InvalidValues_Throw()
    {
        // Act
        var unknownKind = () => new ItemIdentity(ItemKind.Unknown, "Dune");
        var blankTitle = () => new ItemIdentity(ItemKind.Movie, "  ");
        var longTitle = () => new ItemIdentity(ItemKind.Movie, new string('t', ItemIdentity.MaxTitleLength + 1));

        // Assert
        unknownKind.Should().Throw<ArgumentException>().WithParameterName("kind");
        blankTitle.Should().Throw<ArgumentException>().WithParameterName("title");
        longTitle.Should().Throw<ArgumentException>().WithParameterName("title");
    }

    /// <summary>Verifies that a resolution carries the part number and version name of a file.</summary>
    [Fact]
    public void ItemResolution_FileDetails_AreKept()
    {
        // Arrange
        var movie = new ItemIdentity(ItemKind.Movie, "Dune");

        // Act
        var resolution = new ItemResolution(movie) { PartNumber = 2, VersionName = "Director's Cut" };

        // Assert
        resolution.Item.Should().BeSameAs(movie);
        resolution.PartNumber.Should().Be(2);
        resolution.VersionName.Should().Be("Director's Cut");
        new ItemResolution(movie).PartNumber.Should().BeNull();
    }
}
