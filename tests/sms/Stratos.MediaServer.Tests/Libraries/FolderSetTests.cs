// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Scanning;

namespace Stratos.MediaServer.Tests.Libraries;

/// <summary>The merging of changed folders before the watcher scans them (LIB-04.1).</summary>
public sealed class FolderSetTests
{
    /// <summary>Verifies that a folder inside one already waiting is dropped, and that a parent replaces its children.</summary>
    [Fact]
    public void Add_NestedFolders_KeepsOnlyTheOutermost()
    {
        // Arrange
        var set = new FolderSet();

        // Act
        set.Add("Shows/Andor/Season 1");
        set.Add("Shows/Andor/Season 2");
        set.Add("Films");
        set.Add("Shows/Andor");
        set.Add("Shows/Andor/Season 1/Extras");

        // Assert
        set.Folders.Should().BeEquivalentTo("Films", "Shows/Andor");
    }

    /// <summary>Verifies that a folder whose name merely starts like another is not taken to be inside it.</summary>
    [Fact]
    public void Add_SiblingWithSamePrefix_KeepsBoth()
    {
        // Arrange
        var set = new FolderSet();

        // Act
        set.Add("Films");
        set.Add("Films 4K");

        // Assert
        set.Folders.Should().BeEquivalentTo("Films", "Films 4K");
    }

    /// <summary>Verifies that the whole root swallows every folder, before and after it is added.</summary>
    [Fact]
    public void Add_WholeRoot_ReplacesEverything()
    {
        // Arrange
        var set = new FolderSet();
        set.Add("Films");

        // Act
        set.Add(string.Empty);
        set.Add("Shows");

        // Assert
        set.Folders.Should().Equal(string.Empty);
    }

    /// <summary>Verifies the folder a changed path lies in.</summary>
    /// <param name="path">The changed path.</param>
    /// <param name="expected">Its folder.</param>
    [Theory]
    [InlineData("Arrival (2016).mkv", "")]
    [InlineData("Shows/Andor/Season 1/e01.mkv", "Shows/Andor/Season 1")]
    [InlineData("Shows", "")]
    [InlineData("", "")]
    public void FolderOf_Path_ReturnsItsFolder(string path, string expected) =>
        FolderSet.FolderOf(path).Should().Be(expected);
}
