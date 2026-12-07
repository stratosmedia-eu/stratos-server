// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Storage.Smb;

namespace Stratos.Storage.Tests.Smb;

/// <summary>Tests for <see cref="SmbLocation"/>: reading <c>smb://</c> locations and the path rules of SMB.</summary>
public sealed class SmbLocationTests
{
    /// <summary>Verifies that host, port, share, and folder are read from a location, with escapes resolved.</summary>
    /// <param name="location">The location of a root.</param>
    /// <param name="host">The expected host.</param>
    /// <param name="port">The expected port: 445 unless the location names one.</param>
    /// <param name="share">The expected share.</param>
    /// <param name="basePath">The expected folder inside the share, with backslashes.</param>
    [Theory]
    [InlineData("smb://nas/media", "nas", 445, "media", "")]
    [InlineData("smb://nas/media/", "nas", 445, "media", "")]
    [InlineData("smb://nas.local/media/Movies/Kids", "nas.local", 445, "media", @"Movies\Kids")]
    [InlineData("smb://192.0.2.7:1445/media/TV%20Shows", "192.0.2.7", 1445, "media", "TV Shows")]
    [InlineData("smb://nas/media/TV Shows", "nas", 445, "media", "TV Shows")]
    [InlineData("smb://NAS/Größe/Šuma", "nas", 445, "Größe", "Šuma")]
    public void TryParse_SmbLocation_ReturnsItsParts(string location, string host, int port, string share, string basePath)
    {
        // Act
        var parsed = SmbLocation.TryParse(location);

        // Assert
        parsed.Should().Be(new SmbLocation(host, port, share, basePath));
    }

    /// <summary>Verifies that anything that is not a plain SMB address with a host and a share is refused.</summary>
    /// <param name="location">Another scheme, no share, credentials, a query, or a folder that leaves the share.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("/mnt/media")]
    [InlineData("https://nas/media")]
    [InlineData("smb://nas")]
    [InlineData("smb://nas/")]
    [InlineData("smb:///media")]
    [InlineData("smb://user:secret@nas/media")]
    [InlineData("smb://nas/media?x=1")]
    [InlineData("smb://nas/media#part")]
    [InlineData("smb://nas/media/%2e%2e/other")]
    [InlineData("smb://nas/media/a%5Cb")]
    [InlineData("smb://nas/media/file.mkv:stream")]
    public void TryParse_NotAnSmbShareAddress_ReturnsNull(string? location)
    {
        // Act
        var parsed = SmbLocation.TryParse(location);

        // Assert
        parsed.Should().BeNull();
    }

    /// <summary>Verifies that a path with a character SMB reserves is not valid, so no stream or wildcard reaches the server.</summary>
    /// <param name="path">A path with a colon, a wildcard, or another reserved character.</param>
    [Theory]
    [InlineData("film.mkv:hidden-stream")]
    [InlineData("Movies/*")]
    [InlineData("Movies/film?.mkv")]
    [InlineData("a<b")]
    [InlineData("a>b")]
    [InlineData("a|b")]
    [InlineData("a\"b")]
    [InlineData("../other-share")]
    public void IsValidPath_ReservedCharacterOrTraversal_ReturnsFalse(string path)
    {
        // Act
        var valid = SmbLocation.IsValidPath(path);

        // Assert
        valid.Should().BeFalse();
    }

    /// <summary>Verifies that a path below the root becomes a backslash path behind the root's folder.</summary>
    /// <param name="location">The location of the root.</param>
    /// <param name="path">A path below the root.</param>
    /// <param name="expected">The path below the share.</param>
    [Theory]
    [InlineData("smb://nas/media", "", "")]
    [InlineData("smb://nas/media", "Movies/Alpha/Alpha.mkv", @"Movies\Alpha\Alpha.mkv")]
    [InlineData("smb://nas/media/Movies", "", "Movies")]
    [InlineData("smb://nas/media/Movies/Kids", "Alpha/Alpha.mkv", @"Movies\Kids\Alpha\Alpha.mkv")]
    public void ToSharePath_PathBelowTheRoot_ReturnsThePathBelowTheShare(string location, string path, string expected)
    {
        // Arrange
        var parsed = SmbLocation.TryParse(location)!;

        // Act
        var sharePath = parsed.ToSharePath(path);

        // Assert
        sharePath.Should().Be(expected);
    }
}
