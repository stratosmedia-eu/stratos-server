// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: file lists of the stacking tests reduced to one name per case, with the part each name carries, 2026-10-11.
// Derived from: jellyfin/tests/Jellyfin.Naming.Tests/Video/StackTests.cs @ 83d0d0e

using Stratos.Plugin.Video.Naming;

namespace Stratos.Plugin.Video.Tests.Naming;

/// <summary>Multi-file movies: the part a name carries (<c>part1</c>, <c>cd2</c>, <c>Disc 01</c>, <c>parta</c>).</summary>
public sealed class PartParserTests
{
    /// <summary>A part marker gives the part number and the name without the marker.</summary>
    /// <param name="name">The file or folder name.</param>
    /// <param name="baseName">The expected name without the part marker.</param>
    /// <param name="number">The expected part number.</param>
    [Theory]
    [InlineData("Bad Boys (2006) part1.mkv", "Bad Boys (2006)", 1)]
    [InlineData("Bad Boys (2006) part4.mkv", "Bad Boys (2006)", 4)]
    [InlineData("300 (2006) part3.mkv", "300 (2006)", 3)]
    [InlineData("300 2006 part1.mkv", "300 2006", 1)]
    [InlineData("300 part2.mkv", "300", 2)]
    [InlineData("300 (2006) parta.mkv", "300 (2006)", 1)]
    [InlineData("300 (2006) partb.mkv", "300 (2006)", 2)]
    [InlineData("300 (2006) partd.mkv", "300 (2006)", 4)]
    [InlineData("Neverland (2011)[720p][PG][Voted 6.5][Family-Fantasy]part2.mkv", "Neverland (2011)[720p][PG][Voted 6.5][Family-Fantasy]", 2)]
    [InlineData("The Sound of Music (1965) (Disc 01)", "The Sound of Music (1965)", 1)]
    [InlineData("The Sound of Music (1965) (Disc 02)", "The Sound of Music (1965)", 2)]
    [InlineData("300 (2006) part2", "300 (2006)", 2)]
    [InlineData("Movie - cd2.avi", "Movie", 2)]
    [InlineData("Movie.dvd1.mkv", "Movie", 1)]
    [InlineData("Movie pt3.mkv", "Movie", 3)]
    public void TryParse_PartMarker_ReturnsBaseNameAndNumber(string name, string baseName, int number)
    {
        var result = PartParser.TryParse(name);

        Assert.NotNull(result);
        result.BaseName.Should().Be(baseName);
        result.Number.Should().Be(number);
    }

    /// <summary>Names without a part marker are not parts, even when they end in a number or a year.</summary>
    /// <param name="name">The file or folder name.</param>
    [Theory]
    [InlineData("Bad Boys (2006).mkv")]
    [InlineData("Bad Boys 2006.mkv")]
    [InlineData("300 (2006).mkv")]
    [InlineData("Star Trek 1 - The motion picture.mkv")]
    [InlineData("Star Trek 2- The wrath of khan.mkv")]
    [InlineData("Red Riding in the Year of Our Lord 1983 (2009).mkv")]
    [InlineData("Harry Potter and the Deathly Hallows 1.mkv")]
    [InlineData("300a.mkv")]
    [InlineData("300 (2006) parte.mkv")]
    [InlineData("Bad Boys (2006)-trailer.mkv")]
    [InlineData("Avatar")]
    public void TryParse_NoPartMarker_ReturnsNull(string name)
    {
        PartParser.TryParse(name).Should().BeNull();
    }
}
