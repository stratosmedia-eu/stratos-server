// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Video.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Video.Tests.Scanning;

/// <summary>What the video resolver makes of a path: a movie, or an episode with its season and series.</summary>
public sealed class VideoItemResolverTests
{
    private static async Task<ItemResolution?> ResolveAsync(string path, bool isDirectory = false, LibraryContent? content = LibraryContent.Films) =>
        await new VideoItemResolver().ResolveAsync(new ScanEntry(path, isDirectory, isDirectory ? null : 1024, content), TestContext.Current.CancellationToken);

    /// <summary>Verifies the title, year and external ids of a movie.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="title">The expected title.</param>
    /// <param name="year">The expected year, or <c>null</c>.</param>
    /// <param name="tmdb">The expected TMDb id, or <c>null</c>.</param>
    /// <param name="imdb">The expected IMDb id, or <c>null</c>.</param>
    [Theory]
    [InlineData("Movie (2010)/Movie (2010).mkv", "Movie", 2010, null, null)]
    [InlineData("Movie (2010).mkv", "Movie", 2010, null, null)]
    [InlineData("Movie.mkv", "Movie", null, null, null)]
    [InlineData("Tagged Movie (2001) {tmdb-5}/Tagged Movie (2001).mkv", "Tagged Movie", 2001, "5", null)]
    [InlineData("Movie (2010) [imdb-tt0123456]/Movie.mkv", "Movie", 2010, null, "tt0123456")]
    [InlineData("Blade Runner 2049 (2017)/Blade Runner 2049 (2017).mkv", "Blade Runner 2049", 2017, null, null)]
    public async Task ResolveAsync_MoviePath_ReturnsAMovie(string path, string title, int? year, string? tmdb, string? imdb)
    {
        // Act
        var result = await ResolveAsync(path);

        // Assert
        result.Should().NotBeNull();
        var item = result!.Item;
        item.Kind.Should().Be(ItemKind.Movie);
        item.Title.Should().Be(title);
        item.Year.Should().Be(year);
        item.ExternalIds.Tmdb.Should().Be(tmdb);
        item.ExternalIds.Imdb.Should().Be(imdb);
        item.Parent.Should().BeNull();
    }

    /// <summary>Verifies that the part number and the edition of a movie file go to the resolution, not the identity.</summary>
    [Fact]
    public async Task ResolveAsync_PartAndEdition_AreInTheResolution()
    {
        // Act
        var part = await ResolveAsync("Movie (2010)/Movie (2010) - part2.mkv");
        var version = await ResolveAsync("Movie (2010)/Movie (2010) - Director's Cut.mkv");

        // Assert
        part!.Item.Title.Should().Be("Movie");
        part.PartNumber.Should().Be(2);
        part.VersionName.Should().BeNull();
        version!.Item.Title.Should().Be("Movie");
        version.VersionName.Should().Be("Director's Cut");
        version.PartNumber.Should().BeNull();
    }

    /// <summary>Verifies the series → season → episode chain of an episode path.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="series">The expected series title.</param>
    /// <param name="seriesYear">The expected series year, or <c>null</c>.</param>
    /// <param name="season">The expected season number.</param>
    /// <param name="seasonTitle">The expected season title.</param>
    /// <param name="episode">The expected episode number.</param>
    /// <param name="ending">The expected last episode of a range, or <c>null</c>.</param>
    [Theory]
    [InlineData("Show (2019)/Season 4/Show (2019).S04E03.mkv", "Show", 2019, 4, "Season 4", 3, null)]
    [InlineData("Show/Season 1/Show - S01E01-E02.mkv", "Show", null, 1, "Season 1", 1, 2)]
    [InlineData("Show/Season 1/Show - 1x02.mkv", "Show", null, 1, "Season 1", 2, null)]
    [InlineData("Show/Season 3/05 - Title.mkv", "Show", null, 3, "Season 3", 5, null)]
    [InlineData("Show/Specials/Show - S00E01.mkv", "Show", null, 0, "Specials", 1, null)]
    [InlineData("Show/Season 0/03 - Behind the Scenes.mkv", "Show", null, 0, "Specials", 3, null)]
    [InlineData("Season 1/Show S01E02.mkv", "Show", null, 1, "Season 1", 2, null)]
    public async Task ResolveAsync_EpisodePath_ReturnsTheChain(string path, string series, int? seriesYear, int season, string seasonTitle, int episode, int? ending)
    {
        // Act
        var result = await ResolveAsync(path, content: LibraryContent.Series);

        // Assert
        result.Should().NotBeNull();
        var item = result!.Item;
        item.Kind.Should().Be(ItemKind.Episode);
        item.IndexNumber.Should().Be(episode);
        item.IndexNumberEnd.Should().Be(ending);
        item.Title.Should().Be(Path.GetFileNameWithoutExtension(path));
        var seasonIdentity = item.Parent!;
        seasonIdentity.Kind.Should().Be(ItemKind.Season);
        seasonIdentity.Title.Should().Be(seasonTitle);
        seasonIdentity.IndexNumber.Should().Be(season);
        var seriesIdentity = seasonIdentity.Parent!;
        seriesIdentity.Kind.Should().Be(ItemKind.Series);
        seriesIdentity.Title.Should().Be(series);
        seriesIdentity.Year.Should().Be(seriesYear);
        seriesIdentity.Parent.Should().BeNull();
    }

    /// <summary>Verifies that an id tag on the series folder goes to the series.</summary>
    [Fact]
    public async Task ResolveAsync_SeriesFolderWithIdTag_PutsTheIdOnTheSeries()
    {
        // Act
        var result = await ResolveAsync("Show (2019) {tmdb-77}/Season 1/Show S01E01.mkv", content: LibraryContent.Series);

        // Assert
        result!.Item.Parent!.Parent!.ExternalIds.Tmdb.Should().Be("77");
        result.Item.ExternalIds.Values.Should().BeEmpty();
    }

    /// <summary>Verifies that a bare number is never taken for an episode: these are movies with a number in the name.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="title">The expected movie title.</param>
    [Theory]
    [InlineData("Alien 3 (1992)/Alien 3 (1992).mkv", "Alien 3")]
    [InlineData("300 (2006)/300 (2006).mkv", "300")]
    [InlineData("Movie 2 (2012).mkv", "Movie 2")]
    public async Task ResolveAsync_MovieWithNumberInName_IsStillAMovie(string path, string title)
    {
        // Act
        var result = await ResolveAsync(path);

        // Assert
        result!.Item.Kind.Should().Be(ItemKind.Movie);
        result.Item.Title.Should().Be(title);
    }

    /// <summary>Verifies that a disc folder is the movie named after its parent folder.</summary>
    /// <param name="path">The relative path of the disc folder.</param>
    [Theory]
    [InlineData("Movie (2010)/VIDEO_TS")]
    [InlineData("Movie (2010)/BDMV")]
    public async Task ResolveAsync_DiscFolder_IsTheMovieOfItsParent(string path)
    {
        // Act
        var result = await ResolveAsync(path, isDirectory: true);

        // Assert
        result!.Item.Kind.Should().Be(ItemKind.Movie);
        result.Item.Title.Should().Be("Movie");
        result.Item.Year.Should().Be(2010);
    }

    /// <summary>Verifies the paths the resolver cannot tell: it returns <c>null</c> instead of guessing.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="isDirectory">Whether the entry is a folder.</param>
    [Theory]
    [InlineData("VIDEO_TS", true)]
    [InlineData("Movie (2010)", true)]
    [InlineData("Movie (2010)/readme.txt", false)]
    [InlineData("Movie (2010)/Movie (2010)-trailer.mkv", false)]
    [InlineData("S01E02.mkv", false)]
    public async Task ResolveAsync_UnclearPath_ReturnsNull(string path, bool isDirectory)
    {
        // Act
        var result = await ResolveAsync(path, isDirectory, LibraryContent.Series);

        // Assert
        result.Should().BeNull();
    }

    /// <summary>Verifies that a scene-style film name with its year after dots is a movie, never season 20 (GAPS #50), in every kind of library that may hold films.</summary>
    /// <param name="content">What the library holds.</param>
    /// <param name="path">The relative path.</param>
    /// <param name="title">The expected title.</param>
    /// <param name="year">The expected year.</param>
    [Theory]
    [InlineData(LibraryContent.Films, "2 Fast 2 Furious (2003)/2.Fast.2.Furious.2003.1080p.BrRip.x264.YIFY+HI.mp4", "2 Fast 2 Furious", 2003)]
    [InlineData(LibraryContent.Films, "Blade Runner 2049 (2017)/Blade.Runner.2049.2017.1080p.mkv", "Blade Runner 2049", 2017)]
    [InlineData(LibraryContent.Films, "Alien 3 (1992)/Alien.3.1992.mkv", "Alien 3", 1992)]
    [InlineData(LibraryContent.Films, "Eureka S05E00 Christmas Special.mkv", "Eureka S05E00 Christmas Special", null)]
    public async Task ResolveAsync_FilmWithYearInTheName_IsAMovie(LibraryContent content, string path, string title, int? year)
    {
        // Act
        var result = await ResolveAsync(path, content: content);

        // Assert
        result.Should().NotBeNull();
        result!.Item.Kind.Should().Be(ItemKind.Movie);
        result.Item.Title.Should().Be(title);
        result.Item.Year.Should().Be(year);
    }

    /// <summary>Verifies that a Films library never makes an episode, whatever the name looks like.</summary>
    /// <param name="path">The relative path.</param>
    [Theory]
    [InlineData("Show/Season 1/Show - S01E02.mkv")]
    [InlineData("Show/Show.S01E01-E02.mkv")]
    [InlineData("Naruto/Naruto.026-027.mkv")]
    public async Task ResolveAsync_EpisodePathInAFilmsLibrary_IsNeverAnEpisode(string path)
    {
        // Act
        var result = await ResolveAsync(path, content: LibraryContent.Films);

        // Assert
        (result is null || result.Item.Kind == ItemKind.Movie).Should().BeTrue();
    }

    /// <summary>Verifies that a Series library never makes a film: a file that is not an episode is left unresolved.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="isDirectory">Whether the entry is a folder.</param>
    [Theory]
    [InlineData("Movie (2010)/Movie (2010).mkv", false)]
    [InlineData("Show/Behind the scenes.mkv", false)]
    [InlineData("Alien 3 (1992)/Alien.3.1992.mkv", false)]
    [InlineData("Movie (2010)/VIDEO_TS", true)]
    public async Task ResolveAsync_NonEpisodeInASeriesLibrary_IsUnresolved(string path, bool isDirectory)
    {
        // Act
        var result = await ResolveAsync(path, isDirectory, LibraryContent.Series);

        // Assert
        result.Should().BeNull();
    }

    /// <summary>GAPS #51: in a Series library a bare number inside a season folder, and an absolute number inside a "Season N [Ep a - b]" folder, make episodes of that season.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="season">The expected season.</param>
    /// <param name="episode">The expected episode number.</param>
    [Theory]
    [InlineData("Example Hero (2015)/Season 1/Example-Hero.Man.01.1080p.GroupRG.[AB12CD].mkv", 1, 1)]
    [InlineData("Example Ninja (2002)/Example Ninja Season 2 [Ep 028 - 053]/Example Ninja - 028.mkv", 2, 28)]
    public async Task ResolveAsync_SeasonFolderEpisodesInASeriesLibrary_BelongToTheSeason(string path, int season, int episode)
    {
        // Act
        var result = await ResolveAsync(path, content: LibraryContent.Series);

        // Assert
        result.Should().NotBeNull();
        result!.Item.Kind.Should().Be(ItemKind.Episode);
        result.Item.IndexNumber.Should().Be(episode);
        result.Item.Parent!.IndexNumber.Should().Be(season);
        result.Item.Parent.Title.Should().Be($"Season {season}");
    }

    /// <summary>GAPS #51: files in an extras folder are neither episodes nor films, in a Series and in a Films library.</summary>
    /// <param name="content">What the library holds.</param>
    /// <param name="path">The relative path.</param>
    [Theory]
    [InlineData(LibraryContent.Series, "Example Ninja (2002)/BONUS/Opening 1.mkv")]
    [InlineData(LibraryContent.Series, "Example Ninja (2002)/Season 1/BONUS/01.mkv")]
    public async Task ResolveAsync_FileInExtrasFolder_IsUnresolved(LibraryContent content, string path)
    {
        // Act
        var result = await ResolveAsync(path, content: content);

        // Assert
        result.Should().BeNull();
    }

    /// <summary>
    /// GAPS #38: a film in an anime series folder (a numbered "Movie 3", "Show 0 (2021)", or a title with no number) is a movie in a
    /// Films library, and unresolved in a Series library, which never makes a film.
    /// </summary>
    /// <param name="path">The relative path.</param>
    [Theory]
    [InlineData("Cowboy Bebop/Cowboy Bebop - Knockin' on Heaven's Door (2001).mkv")]
    [InlineData("Made in Abyss/Made in Abyss Movie 3 - Dawn of the Deep Soul (2020).mkv")]
    [InlineData("Jujutsu Kaisen/Jujutsu Kaisen 0 (2021).mkv")]
    public async Task ResolveAsync_FilmInASeriesFolder_IsAMovieOnlyInAFilmsLibrary(string path)
    {
        // Act
        var inFilms = await ResolveAsync(path, content: LibraryContent.Films);
        var inSeries = await ResolveAsync(path, content: LibraryContent.Series);

        // Assert
        inFilms.Should().NotBeNull();
        inFilms!.Item.Kind.Should().Be(ItemKind.Movie);
        inSeries.Should().BeNull();
    }

    /// <summary>GAPS #38: an OVA or special marker under a series folder is an episode of "Specials" in a Series and in a Films library.</summary>
    /// <param name="content">What the library holds.</param>
    [Theory]
    [InlineData(LibraryContent.Series)]
    public async Task ResolveAsync_OvaMarker_IsASpecialEpisode(LibraryContent content)
    {
        // Act
        var result = await ResolveAsync("Show/OVAs/Show - OVA 01.mkv", content: content);

        // Assert
        result.Should().NotBeNull();
        result!.Item.Kind.Should().Be(ItemKind.Episode);
        result.Item.IndexNumber.Should().Be(1);
        result.Item.Parent!.IndexNumber.Should().Be(0);
        result.Item.Parent.Title.Should().Be("Specials");
    }

    /// <summary>Verifies that season 0 and episode 0 are episodes of "Specials" in a series library.</summary>
    /// <param name="content">What the library holds.</param>
    /// <param name="path">The relative path.</param>
    /// <param name="series">The expected series.</param>
    /// <param name="season">The expected season number.</param>
    /// <param name="seasonTitle">The expected season title.</param>
    /// <param name="episode">The expected episode number.</param>
    [Theory]
    [InlineData(LibraryContent.Series, "Allo Allo/01 - Allo Allo S1E00 - The British Are Coming.mkv", "Allo Allo", 1, "Season 1", 0)]
    [InlineData(LibraryContent.Series, "Eureka/Season 5/Eureka S05E00 Christmas Special.mkv", "Eureka", 5, "Season 5", 0)]
    [InlineData(LibraryContent.Series, "Modern Family/Modern.Family.S11E00.A.Modern.Farewell.mkv", "Modern Family", 11, "Season 11", 0)]
    [InlineData(LibraryContent.Series, "Show/Show.S00E27.mkv", "Show", 0, "Specials", 27)]
    public async Task ResolveAsync_SpecialEpisode_IsAnEpisode(LibraryContent content, string path, string series, int season, string seasonTitle, int episode)
    {
        // Act
        var result = await ResolveAsync(path, content: content);

        // Assert
        result.Should().NotBeNull();
        var item = result!.Item;
        item.Kind.Should().Be(ItemKind.Episode);
        item.IndexNumber.Should().Be(episode);
        item.Parent!.Title.Should().Be(seasonTitle);
        item.Parent.IndexNumber.Should().Be(season);
        item.Parent.Parent!.Title.Should().Be(series);
    }

    /// <summary>Verifies that a double episode of absolute numbers is one episode with an ending number, in the first season.</summary>
    [Fact]
    public async Task ResolveAsync_DoubleEpisodeInASeriesLibrary_KeepsTheEndingNumber()
    {
        // Act
        var result = await ResolveAsync("Naruto/Naruto.026-027.mkv", content: LibraryContent.Series);

        // Assert
        result.Should().NotBeNull();
        result!.Item.Kind.Should().Be(ItemKind.Episode);
        result.Item.IndexNumber.Should().Be(26);
        result.Item.IndexNumberEnd.Should().Be(27);
        result.Item.Parent!.IndexNumber.Should().Be(1);
        result.Item.Parent.Parent!.Title.Should().Be("Naruto");
    }

    /// <summary>Verifies that a bare number is an episode in a Series library and a film in a Films library.</summary>
    [Fact]
    public async Task ResolveAsync_AbsoluteNumber_IsAnEpisodeOnlyInASeriesLibrary()
    {
        // Act
        var inSeries = await ResolveAsync("Show/Show - 05.mkv", content: LibraryContent.Series);
        var inFilms = await ResolveAsync("Show/Show - 05.mkv", content: LibraryContent.Films);

        // Assert
        inSeries!.Item.Kind.Should().Be(ItemKind.Episode);
        inSeries.Item.IndexNumber.Should().Be(5);
        inFilms!.Item.Kind.Should().Be(ItemKind.Movie);
    }
}
