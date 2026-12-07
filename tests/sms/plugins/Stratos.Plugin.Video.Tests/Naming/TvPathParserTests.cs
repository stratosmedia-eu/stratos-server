// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Video.Naming;

namespace Stratos.Plugin.Video.Tests.Naming;

/// <summary>Episode paths as the Video plugin reads them: series and season folders, specials, absolute numbering, extras.</summary>
public sealed class TvPathParserTests
{
    /// <summary>Series, season, and episode of an episode path.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="series">The expected series name.</param>
    /// <param name="seriesYear">The expected series year, or <c>null</c>.</param>
    /// <param name="season">The expected season, or <c>null</c>.</param>
    /// <param name="episode">The expected episode.</param>
    /// <param name="ending">The expected last episode of a range, or <c>null</c>.</param>
    [Theory]
    [InlineData("Show (2019)/Season 4/Show (2019).S04E03.mkv", "Show", 2019, 4, 3, null)]
    [InlineData("The Simpsons/Season 25/The Simpsons.S25E09.Steal this episode.mp4", "The Simpsons", null, 25, 9, null)]
    [InlineData("Show/Season 1/Show - S01E01-E02.mkv", "Show", null, 1, 1, 2)]
    [InlineData("Show/Season 1/Show S01E01E02E03.mkv", "Show", null, 1, 1, 3)]
    [InlineData("Show/Season 2/Show - 02x03-04.mkv", "Show", null, 2, 3, 4)]
    [InlineData("Show/Season 1/Show - 1x02.mkv", "Show", null, 1, 2, null)]
    [InlineData("Show/S01E02.mkv", "Show", null, 1, 2, null)]
    [InlineData("Show/Season 01/S01E02 - Title.mkv", "Show", null, 1, 2, null)]
    [InlineData("Show/Staffel 3/Show S03E10.mkv", "Show", null, 3, 10, null)]
    [InlineData("1883 (2021)/Season 1/1883 S01E01.mkv", "1883", 2021, 1, 1, null)]
    [InlineData("Show.S01.1080p.WEB-DL/Show.S01E01.1080p.mkv", "Show", null, 1, 1, null)]
    [InlineData("The Wonder Years/The.Wonder.Years.S04.PDTV.x264-JCH/The Wonder Years s04e07 Christmas Party NTSC PDTV.avi", "The Wonder Years", null, 4, 7, null)]
    // the season comes from the folder when the file name has none
    [InlineData("Show/Season 3/05 - Title.mkv", "Show", null, 3, 5, null)]
    [InlineData("Show/Season 2/Episode 16.avi", "Show", null, 2, 16, null)]
    // the series folder wins over the name in the file
    [InlineData("Right Name/Season 1/Wrong Name - S01E01.mkv", "Right Name", null, 1, 1, null)]
    // no series folder: the file name names the series
    [InlineData("Season 1/Show S01E02.mkv", "Show", null, 1, 2, null)]
    [InlineData("Show - S01E02.mkv", "Show", null, 1, 2, null)]
    // a series folder that looks like a number is still the series
    [InlineData("24/Season 1/24 - S01E01.mkv", "24", null, 1, 1, null)]
    public void Parse_EpisodePath_ReadsSeriesSeasonAndEpisode(string path, string series, int? seriesYear, int? season, int episode, int? ending)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.SeriesName.Should().Be(series);
        result.SeriesYear.Should().Be(seriesYear);
        result.SeasonNumber.Should().Be(season);
        result.EpisodeNumber.Should().Be(episode);
        result.EndingEpisodeNumber.Should().Be(ending);
        result.IsSpecial.Should().BeFalse();
    }

    /// <summary>Season 0 is a special, from a Specials folder, an Extras folder, a Season 0 folder, or S00 in the file name.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="episode">The expected episode.</param>
    [Theory]
    [InlineData("Show/Specials/Show - S00E01.mkv", 1)]
    [InlineData("Show/Specials/02 - Recap.mkv", 2)]
    [InlineData("Show/Season 0/03 - Behind the Scenes.mkv", 3)]
    [InlineData("Show/Season 00/Show - S00E04.mkv", 4)]
    [InlineData("Show/Extras/S00E05.mkv", 5)]
    public void Parse_SpecialsPath_IsSeasonZero(string path, int episode)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.SeriesName.Should().Be("Show");
        result.SeasonNumber.Should().Be(0);
        result.EpisodeNumber.Should().Be(episode);
        result.IsSpecial.Should().BeTrue();
    }

    /// <summary>Without a season anywhere the number is absolute: anime and long-running shows.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="series">The expected series name.</param>
    /// <param name="episode">The expected absolute episode number.</param>
    [Theory]
    [InlineData("Anime Show/[Group] Anime Show - 05 [1080p].mkv", "Anime Show", 5)]
    [InlineData("Case Closed (1996-2007)/Case Closed - 317.mkv", "Case Closed", 317)]
    [InlineData("The Simpsons/The Simpsons 889.avi", "The Simpsons", 889)]
    public void Parse_NoSeason_IsAbsolutelyNumbered(string path, string series, int episode)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.SeriesName.Should().StartWith(series);
        result.SeasonNumber.Should().BeNull();
        result.EpisodeNumber.Should().Be(episode);
        result.IsAbsolutelyNumbered.Should().BeTrue();
    }

    /// <summary>GAPS #51: a file with only a number in its name, inside a recognised season folder, is that season's episode.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="season">The expected season.</param>
    /// <param name="episode">The expected episode.</param>
    [Theory]
    [InlineData("Example Hero (2015)/Season 1/Example-Hero.Man.01.1080p.GroupRG.[AB12CD].mkv", 1, 1)]
    [InlineData("Example Hero (2015)/Season 2/Example-Hero.Man.12.1080p.GroupRG.[AB12CD].mkv", 2, 12)]
    [InlineData("Show/Season 1/Show.01.720p.mkv", 1, 1)]
    [InlineData("Show/Season 1/Show.01.720p.x264.mkv", 1, 1)]
    [InlineData("Show/Season 1/Show.2.01.720p.mkv", 1, 1)]
    [InlineData("Show/Season 1/Show.5.1.01.mkv", 1, 1)]
    [InlineData("Show/Season 3/Show.Ep.07.720p.mkv", 3, 7)]
    [InlineData("Show/Season 1/Show_12v2_720p.mkv", 1, 12)]
    [InlineData("Show/Specials/Show.03.1080p.mkv", 0, 3)]
    public void Parse_BareNumberInSeasonFolder_IsTheEpisode(string path, int season, int episode)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.SeasonNumber.Should().Be(season);
        result.EpisodeNumber.Should().Be(episode);
        result.SeriesName.Should().NotBeNullOrEmpty();
    }

    /// <summary>GAPS #51: without a season folder (or in a folder that is only a number) a name with only a number is not guessed at.</summary>
    /// <param name="path">The relative path.</param>
    [Theory]
    [InlineData("Show/Show.01.720p.mkv")]
    [InlineData("Show/2/Show.01.720p.mkv")]
    [InlineData("Show/Season 1/Show.2015.720p.mkv")]
    [InlineData("Show/Season 1/Show.720p.mkv")]
    public void Parse_BareNumberWithoutSeasonFolder_IsNotAnEpisode(string path)
    {
        TvPathParser.Parse(path).Should().BeNull();
    }

    /// <summary>GAPS #51: a season folder with text around the season gives the season, also to files numbered absolutely.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="season">The expected season.</param>
    /// <param name="episode">The expected episode (as the file writes it).</param>
    [Theory]
    [InlineData("Example Ninja (2002)/Example Ninja Season 1 [Ep 001 - 027]/Example Ninja - 001.mkv", 1, 1)]
    [InlineData("Example Ninja (2002)/Example Ninja Season 2 [Ep 028 - 053]/Example Ninja - 028.mkv", 2, 28)]
    [InlineData("Example Ninja (2002)/Example Ninja Season 2 [Ep 028 - 053]/[Group] Example Ninja - 028 [720p].mkv", 2, 28)]
    [InlineData("Example Ninja (2002)/Example Ninja Season 2 [Ep 028 - 053]/Example Ninja 028.mkv", 2, 28)]
    [InlineData("Example Ninja (2002)/Example Ninja Season 2 [Ep 028 - 053]/028.mkv", 2, 28)]
    [InlineData("Example Ninja (2002)/Example Ninja Season 2 [Ep 028 - 053]/Example.Ninja.Ep.028.720p.mkv", 2, 28)]
    [InlineData("Example Ninja (2002)/Example Ninja Season 2 [Ep 028 - 053]/Example Ninja Episode 028 - Title.mkv", 2, 28)]
    [InlineData("Show/Show - 2nd Season (BD 1080p)/Show - 05.mkv", 2, 5)]
    [InlineData("Show/Show Staffel 3/Show - 05.mkv", 3, 5)]
    public void Parse_SeasonFolderWithTextAround_ReadsTheSeason(string path, int season, int episode)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.SeasonNumber.Should().Be(season);
        result.EpisodeNumber.Should().Be(episode);
        path[..path.IndexOf('/', StringComparison.Ordinal)].Should().StartWith(result.SeriesName);
    }

    /// <summary>GAPS #51: a series folder that names its season gives it to a file that carries none.</summary>
    [Fact]
    public void Parse_SeriesFolderNamingASeason_GivesItToTheFile()
    {
        var result = TvPathParser.Parse("Show Season 2/Show - 05.mkv");

        Assert.NotNull(result);
        result.SeriesName.Should().Be("Show");
        result.SeasonNumber.Should().Be(2);
        result.EpisodeNumber.Should().Be(5);
    }

    /// <summary>GAPS #51: files under an extras folder, at any depth, are no episodes.</summary>
    /// <param name="path">The relative path.</param>
    [Theory]
    [InlineData("Example Ninja (2002)/BONUS/Opening 1.mkv")]
    [InlineData("Example Ninja (2002)/BONUS/01.mkv")]
    [InlineData("Example Ninja (2002)/Bonus Features/Making of.mkv")]
    [InlineData("Example Ninja (2002)/Season 1/BONUS/clip 01.mkv")]
    [InlineData("Example Ninja (2002)/Extras/Interviews/S01E01.mkv")]
    [InlineData("Example Ninja (2002)/Season 1/Featurettes/Show - 01.mkv")]
    [InlineData("Example Ninja (2002)/Season 1/Behind The Scenes/Show - 01.mkv")]
    [InlineData("Example Ninja (2002)/Season 1/Deleted Scenes/Show - 01.mkv")]
    [InlineData("Example Ninja (2002)/Special Features/Show - 01.mkv")]
    public void Parse_FileUnderAnExtrasFolder_IsNotAnEpisode(string path)
    {
        TvPathParser.Parse(path).Should().BeNull();
    }

    /// <summary>A daily show is identified by its air date.</summary>
    [Fact]
    public void Parse_DailyShow_ReadsAirDate()
    {
        var result = TvPathParser.Parse("Jeopardy/Jeopardy 2023 07 14 HDTV x264 AC3.mkv");

        Assert.NotNull(result);
        result.SeriesName.Should().Be("Jeopardy");
        result.AirDate.Should().Be(new DateOnly(2023, 7, 14));
        result.EpisodeNumber.Should().BeNull();
        result.IsAbsolutelyNumbered.Should().BeFalse();
    }

    /// <summary>Id tags on the series folder are the series' ids, and their digits do not become an episode number.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="provider">The expected provider.</param>
    /// <param name="id">The expected id.</param>
    [Theory]
    [InlineData("Show {tvdb-79169}/Season 1/Show - S01E01.mkv", "tvdb", "79169")]
    [InlineData("Show (2010) [tvdbid-79169]/Season 1/Show - S01E01.mkv", "tvdb", "79169")]
    [InlineData("Show {tmdb-1396}/S01E01.mkv", "tmdb", "1396")]
    [InlineData("Show {imdb-tt0903747}/Season 1/Show - S01E01.mkv", "imdb", "tt0903747")]
    public void Parse_SeriesFolderWithIdTag_ReturnsSeriesIds(string path, string provider, string id)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.SeriesName.Should().Be("Show");
        result.SeriesExternalIds.Get(provider).Should().Be(id);
        result.SeasonNumber.Should().Be(1);
        result.EpisodeNumber.Should().Be(1);
    }

    /// <summary>A season in the file name wins over the season folder.</summary>
    [Fact]
    public void Parse_FileSeasonDiffersFromFolder_FileWins()
    {
        var result = TvPathParser.Parse("Show/Season 1/Show - S02E03.mkv");

        Assert.NotNull(result);
        result.SeasonNumber.Should().Be(2);
        result.EpisodeNumber.Should().Be(3);
    }

    /// <summary>A path with no series name anywhere still gives season and episode, with no series.</summary>
    [Fact]
    public void Parse_NoSeriesName_ReturnsNullSeries()
    {
        var result = TvPathParser.Parse("S01E02.mkv");

        Assert.NotNull(result);
        result.SeriesName.Should().BeNull();
        result.SeasonNumber.Should().Be(1);
        result.EpisodeNumber.Should().Be(2);
    }

    /// <summary>Extras, samples, other files, and videos with no episode number are not episodes.</summary>
    /// <param name="path">The relative path.</param>
    [Theory]
    [InlineData("Show/Season 1/Featurettes/Making of S01E01.mkv")]
    [InlineData("Show/Trailers/S01E01.mkv")]
    [InlineData("Show/Season 1/Show - S01E01-sample.mkv")]
    [InlineData("Show/Season 1/Show - S01E01.nfo")]
    [InlineData("Show/Season 1/poster.jpg")]
    [InlineData("Show/Season 1/Show - Interview with the cast.mkv")]
    [InlineData("Show/clearlyNotAnEpisode.mkv")]
    [InlineData("")]
    public void Parse_NotAnEpisode_ReturnsNull(string path)
    {
        TvPathParser.Parse(path).Should().BeNull();
    }

    /// <summary>A folder named only "-" above the season folder does not make the parser throw (SEC-03.0).</summary>
    [Fact]
    public void Parse_FolderNamedOnlyADash_DoesNotThrow()
    {
        var result = TvPathParser.Parse("Show/-/Title/01.mkv");

        Assert.NotNull(result);
        result.EpisodeNumber.Should().Be(1);
    }

    /// <summary>
    /// Anime layouts that the first SEC-03.0 rewrite of the bracket expressions lost and the review restored:
    /// the group tag in a folder with <c>Name-05</c> in the file, and nested or stray brackets after the number.
    /// </summary>
    /// <param name="path">The path relative to the library root.</param>
    /// <param name="episode">The absolute episode number expected.</param>
    [Theory]
    [InlineData("[Group] Show/Show-05.mkv", 5)]
    [InlineData("Show/Show - 101 (A (B)).mkv", 101)]
    [InlineData("Show/Show - 101 [a]b].mkv", 101)]
    public void Parse_BracketsAroundAbsoluteNumber_ReturnsTheAbsoluteEpisode(string path, int episode)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.EpisodeNumber.Should().Be(episode);
        result.IsAbsolutelyNumbered.Should().BeTrue();
    }

    /// <summary>
    /// A year in a film's file name (scene style: <c>Name.2003.1080p.mkv</c>) is no season and episode: the four-digit
    /// "SSEE" form never reads a plausible year, a year the folder carries, or a season 0 or episode 0 (GAPS #50).
    /// </summary>
    /// <param name="path">The path relative to the library root.</param>
    [Theory]
    [InlineData("2 Fast 2 Furious (2003)/2.Fast.2.Furious.2003.1080p.BrRip.x264.YIFY+HI.mp4")]
    [InlineData("Alien 3 (1992)/Alien.3.1992.mkv")]
    [InlineData("Blade Runner 2049 (2017)/Blade.Runner.2049.2017.1080p.mkv")]
    [InlineData("Movie (2099)/Movie.2099.mkv")]
    [InlineData("Movie (1900)/Movie.1900.mkv")]
    [InlineData("Old Movie (1895)/Old.Movie.1895.mkv")]
    [InlineData("300 (2006)/300 (2006).mkv")]
    public void Parse_YearInFilmName_IsNotAnEpisode(string path)
    {
        var result = TvPathParser.Parse(path);

        (result is null || result.SeasonNumber is null).Should().BeTrue();
    }

    /// <summary>The "SSEE" form still reads a season and an episode that are no year: <c>Show.0102</c> is season 1, episode 2.</summary>
    /// <param name="path">The path relative to the library root.</param>
    /// <param name="season">The expected season.</param>
    /// <param name="episode">The expected episode.</param>
    [Theory]
    [InlineData("Show/Show.0102.mkv", 1, 2)]
    [InlineData("Show/Show.1803.mkv", 18, 3)]
    [InlineData("Show/Show.203.mkv", 2, 3)]
    public void Parse_SeasonAndEpisodeInOneNumber_ReadsBoth(string path, int season, int episode)
    {
        var result = TvPathParser.Parse(path);

        result.Should().NotBeNull();
        result!.SeasonNumber.Should().Be(season);
        result.EpisodeNumber.Should().Be(episode);
    }

    /// <summary>Season 0 and episode 0 are specials when they are written out: <c>S01E00</c>, <c>S00E27</c>.</summary>
    /// <param name="path">The path relative to the library root.</param>
    /// <param name="series">The expected series name.</param>
    /// <param name="season">The expected season.</param>
    /// <param name="episode">The expected episode.</param>
    [Theory]
    [InlineData("Allo Allo/01 - Allo Allo S1E00 - The British Are Coming.mkv", "Allo Allo", 1, 0)]
    [InlineData("Eureka/Season 5/Eureka S05E00 Christmas Special.mkv", "Eureka", 5, 0)]
    [InlineData("Modern Family/Modern.Family.S11E00.A.Modern.Farewell.mkv", "Modern Family", 11, 0)]
    [InlineData("Show/Show.S00E27.mkv", "Show", 0, 27)]
    public void Parse_SpecialWrittenOut_ReadsSeasonAndEpisodeZero(string path, string series, int season, int episode)
    {
        var result = TvPathParser.Parse(path);

        result.Should().NotBeNull();
        result!.SeriesName.Should().Be(series);
        result.SeasonNumber.Should().Be(season);
        result.EpisodeNumber.Should().Be(episode);
    }

    /// <summary>A double episode written as two absolute numbers is one file with an ending number, not season 0.</summary>
    /// <param name="path">The path relative to the library root.</param>
    /// <param name="series">The expected series name.</param>
    /// <param name="season">The expected season: <c>null</c> without a season folder.</param>
    /// <param name="first">The expected first episode.</param>
    /// <param name="last">The expected last episode.</param>
    [Theory]
    [InlineData("Naruto/Naruto.026-027.mkv", "Naruto", null, 26, 27)]
    [InlineData("Naruto/Naruto.026-027.1080p.mkv", "Naruto", null, 26, 27)]
    [InlineData("Naruto/Season 1/Naruto 26-27.mkv", "Naruto", 1, 26, 27)]
    [InlineData("Show/Show_105-106.mkv", "Show", null, 105, 106)]
    public void Parse_DoubleEpisodeOfAbsoluteNumbers_ReadsBothNumbers(string path, string series, int? season, int first, int last)
    {
        var result = TvPathParser.Parse(path);

        result.Should().NotBeNull();
        result!.SeriesName.Should().Be(series);
        result.SeasonNumber.Should().Be(season);
        result.EpisodeNumber.Should().Be(first);
        result.EndingEpisodeNumber.Should().Be(last);
    }

    /// <summary>Folders above the series folder are grouping folders: not the series, their id tags ignored (ORG-01).</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="series">The expected series name.</param>
    /// <param name="year">The expected series year, or <c>null</c>.</param>
    /// <param name="season">The expected season, or <c>null</c>.</param>
    /// <param name="episode">The expected episode.</param>
    /// <param name="groups">The expected grouping folders, outermost first, joined by <c>/</c>.</param>
    [Theory]
    [InlineData("Animated/Batman The Animated Series/Season 1/S01E01.mkv", "Batman The Animated Series", null, 1, 1, "Animated")]
    [InlineData("Shows/Animated/Batman The Animated Series/Season 1/S01E01.mkv", "Batman The Animated Series", null, 1, 1, "Shows/Animated")]
    [InlineData("Shows/Live Action/Show/S01E01.mkv", "Show", null, 1, 1, "Shows/Live Action")]
    [InlineData("Animated/Batman TAS/Season 1/S01E01.mkv", "Batman TAS", null, 1, 1, "Animated")]
    // season-less episodes directly in the series folder
    [InlineData("Korean/Show/05 - Title.mkv", "Show", null, null, 5, "Korean")]
    [InlineData("Animated (2020)/Show/Show - S02E03.mkv", "Show", null, 2, 3, "Animated (2020)")]
    [InlineData("Animated {tmdb-99}/Show (2019)/Season 1/S01E01.mkv", "Show", 2019, 1, 1, "Animated")]
    [InlineData("English/Show/Disc 1/S01E01.mkv", "Show", null, 1, 1, "English")]
    // a release folder under a group is the series; under a folder of the same name it is a season level
    [InlineData("Animated/Show.S01.1080p.WEB-DL/Show.S01E01.mkv", "Show", null, 1, 1, "Animated")]
    [InlineData("Animated/Naruto/Naruto Season 1 [Ep 001 - 027]/001.mkv", "Naruto", null, 1, 1, "Animated")]
    [InlineData("Show/Season 1/S01E01.mkv", "Show", null, 1, 1, "")]
    // a folder per episode is a level below the series
    [InlineData("Show/Season 1/Show.S01E01.1080p.WEB/Show.S01E01.1080p.WEB.mkv", "Show", null, 1, 1, "")]
    [InlineData("Show (2019)/Show.S01E02.Title.1080p/Show.S01E02.mkv", "Show", 2019, 1, 2, "")]
    [InlineData("Korean/Show/Season 2/Show.S02E05.720p/Show.S02E05.720p.mkv", "Show", null, 2, 5, "Korean")]
    [InlineData("Show/Show.S01E01/Show.S01E01.mkv", "Show", null, 1, 1, "")]
    public void Parse_GroupingFolders_AreReturnedAndNeverTheSeries(string path, string series, int? year, int? season, int episode, string groups)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.SeriesName.Should().Be(series);
        result.SeriesYear.Should().Be(year);
        result.SeasonNumber.Should().Be(season);
        result.EpisodeNumber.Should().Be(episode);
        string.Join('/', result.GroupFolders).Should().Be(groups);
    }

    /// <summary>An id tag on a grouping folder is ignored; the one on the series folder is used.</summary>
    [Fact]
    public void Parse_IdTagOnGroupingFolder_IsIgnored()
    {
        var onGroup = TvPathParser.Parse("Animated [tmdbid-5]/Show/Season 1/S01E01.mkv");
        var onBoth = TvPathParser.Parse("Animated [tmdbid-5]/Show [tmdbid-7]/Season 1/S01E01.mkv");

        Assert.NotNull(onGroup);
        Assert.NotNull(onBoth);
        onGroup.SeriesExternalIds.Should().Be(Stratos.Sdk.Items.ExternalIdsDto.Empty);
        onBoth.SeriesExternalIds.Tmdb.Should().Be("7");
    }
}
