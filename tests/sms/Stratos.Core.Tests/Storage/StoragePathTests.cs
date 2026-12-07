// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;

namespace Stratos.Core.Tests.Storage;

/// <summary>Tests for <see cref="StoragePath"/>: the one form of a path below a root.</summary>
public sealed class StoragePathTests
{
    /// <summary>Verifies that relative paths with '/' between ordinary names are valid, the empty path included.</summary>
    /// <param name="path">The root, one segment, nested segments, and names with spaces, dots, and Unicode.</param>
    [Theory]
    [InlineData("")]
    [InlineData("Movies")]
    [InlineData("Movies/Alpha (2001)/Alpha (2001).mkv")]
    [InlineData(".hidden/..data/file.")]
    [InlineData("Größe & Šuma/Čaj für zwei.mp4")]
    [InlineData("a:b")]
    public void IsValid_RelativePath_ReturnsTrue(string path)
    {
        // Act
        var valid = StoragePath.IsValid(path);

        // Assert
        valid.Should().BeTrue();
    }

    /// <summary>Verifies that anything that could leave the root, or that another storage would read differently, is not valid.</summary>
    /// <param name="path">Paths with <c>.</c> or <c>..</c> segments, empty segments, backslashes, or control characters.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("..")]
    [InlineData("a/..")]
    [InlineData("a/../b")]
    [InlineData(".")]
    [InlineData("a/./b")]
    [InlineData("/a")]
    [InlineData("a/")]
    [InlineData("a//b")]
    [InlineData("/")]
    [InlineData(@"a\b")]
    [InlineData(@"..\..\etc")]
    [InlineData("a\0b")]
    [InlineData("a\tb")]
    public void IsValid_PathOutsideTheForm_ReturnsFalse(string? path)
    {
        // Act
        var valid = StoragePath.IsValid(path);

        // Assert
        valid.Should().BeFalse();
    }

    /// <summary>Verifies that the length limit is the last valid length.</summary>
    [Fact]
    public void IsValid_PathLongerThanTheLimit_ReturnsFalse()
    {
        // Arrange
        var longest = new string('a', StoragePath.MaxLength);

        // Act
        var atLimit = StoragePath.IsValid(longest);
        var overLimit = StoragePath.IsValid(longest + "a");

        // Assert
        atLimit.Should().BeTrue();
        overLimit.Should().BeFalse();
    }

    /// <summary>Verifies that a name is appended with one separator, and without one below the root.</summary>
    /// <param name="directory">The path of the directory.</param>
    /// <param name="name">The name inside it.</param>
    /// <param name="expected">The path of the child.</param>
    [Theory]
    [InlineData("", "Movies", "Movies")]
    [InlineData("Movies", "Alpha", "Movies/Alpha")]
    [InlineData("Movies/Alpha", "Alpha.mkv", "Movies/Alpha/Alpha.mkv")]
    public void Combine_DirectoryAndName_ReturnsThePathOfTheChild(string directory, string name, string expected)
    {
        // Act
        var path = StoragePath.Combine(directory, name);

        // Assert
        path.Should().Be(expected);
    }

    /// <summary>Verifies that the name is the last segment, and empty for the root.</summary>
    /// <param name="path">The path.</param>
    /// <param name="expected">Its last segment.</param>
    [Theory]
    [InlineData("", "")]
    [InlineData("Movies", "Movies")]
    [InlineData("Movies/Alpha/Alpha.mkv", "Alpha.mkv")]
    public void GetName_Path_ReturnsTheLastSegment(string path, string expected)
    {
        // Act
        var name = StoragePath.GetName(path);

        // Assert
        name.Should().Be(expected);
    }
}
