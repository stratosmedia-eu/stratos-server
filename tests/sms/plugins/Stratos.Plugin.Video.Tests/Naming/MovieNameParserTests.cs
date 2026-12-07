// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: Stratos cases for the composed movie parser; the version-name file names follow Jellyfin's MultiVersionTests, 2026-10-11.
// Derived from: jellyfin/tests/Jellyfin.Naming.Tests/Video/MultiVersionTests.cs @ 83d0d0e

using Stratos.Plugin.Video.Naming;

namespace Stratos.Plugin.Video.Tests.Naming;

/// <summary>Movie paths as the Video plugin reads them: folder and file layouts, id tags, parts, and versions.</summary>
public sealed class MovieNameParserTests
{
    /// <summary>Title, year, ids, part, and version of a movie path.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="title">The expected title.</param>
    /// <param name="year">The expected year, or <c>null</c>.</param>
    /// <param name="tmdb">The expected TMDb id, or <c>null</c>.</param>
    /// <param name="imdb">The expected IMDb id, or <c>null</c>.</param>
    /// <param name="part">The expected part number, or <c>null</c>.</param>
    /// <param name="version">The expected version name, or <c>null</c>.</param>
    [Theory]
    // folder and file named alike
    [InlineData("Movie (2010)/Movie (2010).mkv", "Movie", 2010, null, null, null, null)]
    [InlineData("Movie (2010).mkv", "Movie", 2010, null, null, null, null)]
    [InlineData("Movie.mkv", "Movie", null, null, null, null, null)]
    [InlineData("The Wolf of Wall Street (2013)/The Wolf of Wall Street (2013).mkv", "The Wolf of Wall Street", 2013, null, null, null, null)]
    [InlineData("St. Vincent (2014)/St. Vincent (2014).mp4", "St. Vincent", 2014, null, null, null, null)]
    // the folder was named on purpose: it wins over the file name
    [InlineData("300 (2007)/300 (2006).mkv", "300", 2007, null, null, null, null)]
    [InlineData("Rain Man 1988 REMASTERED 1080p BluRay x264 AAC - JEFF/Rain Man 1988 REMASTERED 1080p BluRay x264 AAC - JEFF.mp4", "Rain Man", 1988, null, null, null, null)]
    [InlineData("Movie (2010)/movie.mkv", "Movie", 2010, null, null, null, null)]
    // a folder without year or id: the file name decides
    [InlineData("Arrival/Arrival.2016.2160p.Blu-Ray.HEVC.mkv", "Arrival", 2016, null, null, null, null)]
    [InlineData("Movies/M/Movie 1.mkv", "Movie 1", null, null, null, null, null)]
    // "YYYY - Title" folders (GAPS #135): the year leads, the title follows the dash
    [InlineData("1962 - Dr. No/1962 - Dr. No 1080p DTS HighCode.mkv", "Dr. No", 1962, null, null, null, null)]
    [InlineData("1962 - Dr. No/1962 - Dr. No.mkv", "Dr. No", 1962, null, null, null, null)]
    [InlineData("2001 - A Space Odyssey.mkv", "A Space Odyssey", 2001, null, null, null, null)]
    // id tags in the folder, the file, or both
    [InlineData("The Matrix (1999) {tmdb-603}/The Matrix (1999).mkv", "The Matrix", 1999, "603", null, null, null)]
    [InlineData("The Matrix (1999) {imdb-tt0133093}/The Matrix (1999) {imdb-tt0133093}.mkv", "The Matrix", 1999, null, "tt0133093", null, null)]
    [InlineData("The Matrix (1999) [tmdbid-603]/matrix.mkv", "The Matrix", 1999, "603", null, null, null)]
    [InlineData("The Matrix {tmdb-603}.mkv", "The Matrix", null, "603", null, null, null)]
    [InlineData("The Matrix (1999) {tmdb-603}/The Matrix (1999) {imdb-tt0133093}.mkv", "The Matrix", 1999, "603", "tt0133093", null, null)]
    [InlineData("Tagged Movie/Tagged Movie {tmdb-5}.mkv", "Tagged Movie", null, "5", null, null, null)]
    // parts
    [InlineData("Bad Boys (2006)/Bad Boys (2006) part1.mkv", "Bad Boys", 2006, null, null, 1, null)]
    [InlineData("Bad Boys (2006)/Bad Boys (2006) part2.mkv", "Bad Boys", 2006, null, null, 2, null)]
    [InlineData("Bad Boys (2006)/Bad Boys (2006) cd2.avi", "Bad Boys", 2006, null, null, 2, null)]
    [InlineData("Bad Boys {tmdb-9} part3.mkv", "Bad Boys", null, "9", null, 3, null)]
    // versions and editions
    [InlineData("Title (2010)/Title (2010) - Director's Cut.mkv", "Title", 2010, null, null, null, "Director's Cut")]
    [InlineData("Title (2010)/Title (2010) - 1080p.mkv", "Title", 2010, null, null, null, "1080p")]
    [InlineData("Title (2010)/Title (2010) [hsbs].mkv", "Title", 2010, null, null, null, "hsbs")]
    [InlineData("The Phantom of the Opera (1925)/The Phantom of the Opera (1925) - 1929 version.mkv", "The Phantom of the Opera", 1925, null, null, null, "1929 version")]
    [InlineData("X-Men Days of Future Past/X-Men Days of Future Past - apple.mkv", "X-Men Days of Future Past", null, null, null, null, "apple")]
    [InlineData("X-Men Days of Future Past/X-Men Days of Future Past [banana].mp4", "X-Men Days of Future Past", null, null, null, null, "banana")]
    [InlineData("Title (2010)/Title (2010) {edition-Theatrical}.mkv", "Title", 2010, null, null, null, "Theatrical")]
    [InlineData("Title (2010)/Title (2010) {tmdb-7} {edition-Extended}.mkv", "Title", 2010, "7", null, null, "Extended")]
    [InlineData("Title (2010)/Title (2010) - Director's Cut part2.mkv", "Title", 2010, null, null, 2, "Director's Cut")]
    [InlineData("Movie/Movie.mkv", "Movie", null, null, null, null, null)]
    public void Parse_MoviePath_ReadsTitleYearIdsPartAndVersion(string path, string title, int? year, string? tmdb, string? imdb, int? part, string? version)
    {
        var result = MovieNameParser.Parse(path);

        Assert.NotNull(result);
        result.Title.Should().Be(title);
        result.Year.Should().Be(year);
        result.ExternalIds.Tmdb.Should().Be(tmdb);
        result.ExternalIds.Imdb.Should().Be(imdb);
        result.PartNumber.Should().Be(part);
        result.VersionName.Should().Be(version);
    }

    /// <summary>A disc folder is read like a file: title, year, and part.</summary>
    [Fact]
    public void Parse_DiscFolder_ReadsTitleYearAndPart()
    {
        var result = MovieNameParser.Parse("Musicals/The Sound of Music (1965) (Disc 02)", isDirectory: true);

        Assert.NotNull(result);
        result.Title.Should().Be("The Sound of Music");
        result.Year.Should().Be(1965);
        result.PartNumber.Should().Be(2);
    }

    /// <summary>A movie folder with a dot in its name keeps it: a folder has no extension.</summary>
    [Fact]
    public void Parse_FolderWithDotInName_KeepsFullName()
    {
        var result = MovieNameParser.Parse("St. Vincent (2014)", isDirectory: true);

        Assert.NotNull(result);
        result.Title.Should().Be("St. Vincent");
        result.Year.Should().Be(2014);
    }

    /// <summary>Extras, samples, and files that are not videos are not movies.</summary>
    /// <param name="path">The relative path.</param>
    [Theory]
    [InlineData("Movie (2010)/trailer.mkv")]
    [InlineData("Movie (2010)/Movie (2010)-trailer.mkv")]
    [InlineData("Movie (2010)/Movie (2010).sample.mkv")]
    [InlineData("Movie (2010)/sample.mkv")]
    [InlineData("Movie (2010)/Trailers/Teaser.mkv")]
    [InlineData("Movie (2010)/Featurettes/Making of.mp4")]
    [InlineData("Movie (2010)/Behind The Scenes/Making of.mp4")]
    [InlineData("Movie (2010)/Movie (2010).nfo")]
    [InlineData("Movie (2010)/poster.jpg")]
    [InlineData("Movie (2010)/Movie (2010).srt")]
    [InlineData("")]
    [InlineData("/")]
    public void Parse_ExtraOrNonVideo_ReturnsNull(string path)
    {
        MovieNameParser.Parse(path).Should().BeNull();
    }

    /// <summary>A title that merely looks like an extras word is still a movie.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="title">The expected title.</param>
    [Theory]
    [InlineData("I Live In A Trailer (2012)/I Live In A Trailer (2012).mkv", "I Live In A Trailer")]
    [InlineData("The DNA Sample (2015).mkv", "The DNA Sample")]
    [InlineData("The Big Short (2015)/The Big Short (2015).mkv", "The Big Short")]
    public void Parse_TitleResemblingExtra_IsAMovie(string path, string title)
    {
        var result = MovieNameParser.Parse(path);

        Assert.NotNull(result);
        result.Title.Should().Be(title);
    }

    /// <summary>A folder that groups films (a language, a quality, a genre) is never the title; it is returned as a grouping folder (ORG-03).</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="title">The expected title.</param>
    /// <param name="year">The expected year, or <c>null</c>.</param>
    /// <param name="version">The expected version name, or <c>null</c>.</param>
    /// <param name="groups">The expected grouping folders, outermost first, joined by <c>/</c>.</param>
    [Theory]
    [InlineData("English/Movie.mkv", "Movie", null, null, "English")]
    [InlineData("English (2020)/Movie.mkv", "Movie", null, null, "English (2020)")]
    [InlineData("English (2020)/Movie (2010).mkv", "Movie", 2010, null, "English (2020)")]
    [InlineData("Movies/Korean/Movie (2012)/Movie (2012).mkv", "Movie", 2012, null, "Korean")]
    [InlineData("4K/Kids/Movie (2015).mkv", "Movie", 2015, null, "4K/Kids")]
    [InlineData("English/Movie (2020)/Movie (2020) - 4K.mkv", "Movie", 2020, "4K", "English")]
    [InlineData("English/Movie (2020)/Movie (2020) - 1080p.mkv", "Movie", 2020, "1080p", "English")]
    [InlineData("Movies/Movie (2020)/Movie (2020).mkv", "Movie", 2020, null, "")]
    // a folder named like its file is the film; an id tag names a film on purpose
    [InlineData("Drama (2019)/Drama (2019).mkv", "Drama", 2019, null, "")]
    [InlineData("Heat (1995) {tmdb-949}/heat.mkv", "Heat", 1995, null, "")]
    public void Parse_GroupingFolder_IsNeverTheTitle(string path, string title, int? year, string? version, string groups)
    {
        var result = MovieNameParser.Parse(path);

        Assert.NotNull(result);
        result.Title.Should().Be(title);
        result.Year.Should().Be(year);
        result.VersionName.Should().Be(version);
        string.Join('/', result.GroupFolders).Should().Be(groups);
    }
}
