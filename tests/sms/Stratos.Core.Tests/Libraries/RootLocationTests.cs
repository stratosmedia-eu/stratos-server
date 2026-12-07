// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Libraries;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Tests.Libraries;

/// <summary>Tests the normal form and the comparisons of root locations (LIB-02.1).</summary>
public sealed class RootLocationTests
{
    /// <summary>Verifies that the spellings of one local place come out as one normal form.</summary>
    /// <param name="location">A spelling of a local path.</param>
    /// <param name="expected">Its normal form.</param>
    [Theory]
    [InlineData("/", "/")]
    [InlineData("//", "/")]
    [InlineData("/media/movies/", "/media/movies")]
    [InlineData("/media//movies/./", "/media/movies")]
    [InlineData(@"/media/back\slash", @"/media/back\slash")]
    [InlineData(@"d:\", @"D:\")]
    [InlineData("d:/Media/Movies/", @"D:\Media\Movies")]
    [InlineData(@"D:\Media\\.\Movies\", @"D:\Media\Movies")]
    [InlineData(@"\\nas\media\movies\", @"\\nas\media\movies")]
    [InlineData("//nas/media", "/nas/media")]
    public void Normalize_LocalSpellings_ReturnsNormalForm(string location, string expected)
    {
        // Act
        var normal = RootLocation.Normalize(StorageKind.Local, location);

        // Assert
        normal.Should().Be(expected);
    }

    /// <summary>Verifies that local paths that only look absolute, or that traverse, have no normal form.</summary>
    /// <param name="location">A path that is not a valid local root.</param>
    [Theory]
    [InlineData("media")]
    [InlineData("/media/../etc")]
    [InlineData(@"D:\Media\..")]
    [InlineData(@"D:\Media\file:stream")]
    [InlineData(@"\\nas")]
    [InlineData(@"\\nas\")]
    [InlineData(@"\\?\C:\Media")]
    [InlineData(@"\\.\PhysicalDrive0\x")]
    [InlineData("D:Media")]
    public void Normalize_InvalidLocalPath_ReturnsNull(string location)
    {
        // Act
        var normal = RootLocation.Normalize(StorageKind.Local, location);

        // Assert
        normal.Should().BeNull();
    }

    /// <summary>Verifies the normal form of SMB addresses: lower-case host, no default port, names unescaped and stable.</summary>
    /// <param name="location">A spelling of an SMB address.</param>
    /// <param name="expected">Its normal form.</param>
    [Theory]
    [InlineData("smb://NAS/Media/", "smb://nas/Media")]
    [InlineData("SMB://nas:445/media", "smb://nas/media")]
    [InlineData("smb://nas:1445/media", "smb://nas:1445/media")]
    [InlineData("smb://nas/My%20Media//Movies", "smb://nas/My Media/Movies")]
    [InlineData("smb://nas/100%25", "smb://nas/100%25")]
    [InlineData("smb://nas/a%23b", "smb://nas/a%23b")]
    public void Normalize_SmbSpellings_ReturnsNormalForm(string location, string expected)
    {
        // Act
        var normal = RootLocation.Normalize(StorageKind.Smb, location);

        // Assert
        normal.Should().Be(expected);
        RootLocation.Normalize(StorageKind.Smb, normal!).Should().Be(normal, "the normal form must not change when it is read again");
    }

    /// <summary>Verifies that SMB addresses that escape their share or carry reserved characters have no normal form.</summary>
    /// <param name="location">An SMB address that is not a valid root.</param>
    [Theory]
    [InlineData("smb://nas/media/%2e%2e/other")]
    [InlineData("smb://nas/media/%2E%2E")]
    [InlineData("smb://nas/media/..")]
    [InlineData("smb://nas/media/a%5Cb")]
    [InlineData("smb://nas/media/a%3Ab")]
    [InlineData("smb://nas/media/a%2Ab")]
    [InlineData("smb://nas")]
    [InlineData("smb://user@nas/media")]
    public void Normalize_InvalidSmbAddress_ReturnsNull(string location)
    {
        // Act
        var normal = RootLocation.Normalize(StorageKind.Smb, location);

        // Assert
        normal.Should().BeNull();
    }

    /// <summary>Verifies the containment rule: the same place or a folder below it, never a sibling that shares a prefix.</summary>
    /// <param name="kind">The kind of both roots.</param>
    /// <param name="outer">The location that may contain the other.</param>
    /// <param name="inner">The location that may lie inside.</param>
    /// <param name="expected">Whether <paramref name="inner"/> lies inside <paramref name="outer"/>.</param>
    [Theory]
    [InlineData(StorageKind.Local, "/media", "/media", true)]
    [InlineData(StorageKind.Local, "/media", "/media/movies", true)]
    [InlineData(StorageKind.Local, "/media", "/media2", false)]
    [InlineData(StorageKind.Local, "/media/movies", "/media", false)]
    [InlineData(StorageKind.Local, "/", "/media", true)]
    [InlineData(StorageKind.Local, @"D:\", @"D:\Media", true)]
    [InlineData(StorageKind.Local, @"D:\Media", @"d:\media\Movies", true)]
    [InlineData(StorageKind.Local, @"D:\Media", @"D:\Media2", false)]
    [InlineData(StorageKind.Local, @"\\nas\media", @"\\NAS\Media\movies", true)]
    [InlineData(StorageKind.Smb, "smb://nas/media", "smb://nas/MEDIA/movies", true)]
    [InlineData(StorageKind.Smb, "smb://nas/media", "smb://nas/media2", false)]
    public void Contains_Locations_FollowsSeparatorAndCaseRules(StorageKind kind, string outer, string inner, bool expected)
    {
        // Act
        var contains = RootLocation.Contains(kind, outer, inner);

        // Assert
        contains.Should().Be(expected);
    }

    /// <summary>Verifies that Unix paths compare by case, except on macOS.</summary>
    [Fact]
    public void AreSame_UnixPathsDifferingInCase_DependsOnTheOperatingSystem()
    {
        // Act
        var same = RootLocation.AreSame(StorageKind.Local, "/media/Movies", "/media/movies");

        // Assert
        same.Should().Be(OperatingSystem.IsMacOS());
    }
}
