// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Music.Grouping;

namespace Stratos.Plugin.Music.Tests.Grouping;

/// <summary>Tests for <see cref="AlbumFolder"/>: what folders say about an album.</summary>
public sealed class AlbumFolderTests
{
    /// <summary>Verifies how common layouts are read.</summary>
    /// <param name="trackPath">The track's path.</param>
    /// <param name="path">The expected album folder.</param>
    /// <param name="title">The expected title.</param>
    /// <param name="artist">The expected artist.</param>
    /// <param name="year">The expected year (0 for none).</param>
    /// <param name="disc">The expected disc (0 for none).</param>
    [Theory]
    [InlineData("ABBA/Arrival (1976)/01.flac", "ABBA/Arrival (1976)", "Arrival", "ABBA", 1976, 0)]
    [InlineData("Pink Floyd/The Wall/CD2/01.flac", "Pink Floyd/The Wall", "The Wall", "Pink Floyd", 0, 2)]
    [InlineData("Pink Floyd/The Wall/Disc 1/01.flac", "Pink Floyd/The Wall", "The Wall", "Pink Floyd", 0, 1)]
    [InlineData("Unknown Band - Demo Tape (2001)/03.ogg", "Unknown Band - Demo Tape (2001)", "Demo Tape", "Unknown Band", 2001, 0)]
    [InlineData("1999 - Album/01.mp3", "1999 - Album", "Album", null, 1999, 0)]
    [InlineData("Music/Artist/[2004] Album/01.mp3", "Music/Artist/[2004] Album", "Album", "Artist", 2004, 0)]
    [InlineData("loose.mp3", "", null, null, 0, 0)]
    [InlineData("CD1/01.mp3", "", null, null, 0, 1)]
    public void Parse_Layout_IsRead(string trackPath, string path, string? title, string? artist, int year, int disc)
    {
        // Act
        var folder = AlbumFolder.Parse(trackPath);

        // Assert
        folder.Should().Be(new AlbumFolder(path, title, artist, year == 0 ? null : year, disc == 0 ? null : disc));
    }
}
