// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Video.Naming;

namespace Stratos.Plugin.Video.Tests.Naming;

/// <summary>
/// Acceptance tests for anime episode path layouts (VID-T1): fansub groups, absolute numbering across seasons,
/// season-and-episode formats, specials and Season 0 folders, dual-audio and media tags, multi-episode ranges,
/// and revision/version tags.
/// </summary>
public sealed class AnimeAcceptanceTests
{
    /// <summary>Fansub release naming with group tags, resolution, and checksum brackets reads series and absolute episode.</summary>
    /// <param name="path">The relative path of the fansub release.</param>
    /// <param name="series">The expected series name.</param>
    /// <param name="episode">The expected absolute episode number.</param>
    [Theory]
    [InlineData("[SubsPlease] Sousou no Frieren - 01 (1080p) [ABCD1234].mkv", "Sousou no Frieren", 1)]
    [InlineData("[Erai-raws] Jujutsu Kaisen 2nd Season - 01 [1080p][Multiple Subtitle].mkv", "Jujutsu Kaisen 2nd Season", 1)]
    [InlineData("[HorribleSubs] Bleach - 366 [720p].mkv", "Bleach", 366)]
    [InlineData("[Dame-Desu-Yo] Shingeki no Kyojin - 01 (1280x720 10bit AAC) [12345678].mkv", "Shingeki no Kyojin", 1)]
    [InlineData("[Anime Time] Solo Leveling - 01 [1080p][HEVC 10bit x265][AAC].mkv", "Solo Leveling", 1)]
    [InlineData("[ASW] Boku no Hero Academia - 01 [720p x265].mkv", "Boku no Hero Academia", 1)]
    [InlineData("[EMBER] Spy x Family - 01 [1080p].mkv", "Spy x Family", 1)]
    [InlineData("[Cleo] Fullmetal Alchemist Brotherhood - 01 [Dual Audio 1080p].mkv", "Fullmetal Alchemist Brotherhood", 1)]
    [InlineData("[Group] Show Name [04][BDRIP].mkv", "Show Name", 4)]
    [InlineData("[Commie] Psycho-Pass - 01 [BD 720p AAC].mkv", "Psycho-Pass", 1)]
    [InlineData("[Erai-raws] Dandadan - 01 [1080p][Multiple Subtitle].mkv", "Dandadan", 1)]
    [InlineData("[SubsPlease] Oshi no Ko - 01 [1080p].mkv", "Oshi no Ko", 1)]
    [InlineData("[SubsPlease] Mushoku Tensei - 01 (1080p).mkv", "Mushoku Tensei", 1)]
    [InlineData("[SubsPlease] Cyberpunk - Edgerunners - 01 (1080p).mkv", "Cyberpunk - Edgerunners", 1)]
    [InlineData("[SubsPlease] Shangri-La Frontier - 01 (1080p).mkv", "Shangri-La Frontier", 1)]
    [InlineData("[SubsPlease] Vinland Saga - 24 [1080p].mkv", "Vinland Saga", 24)]
    public void Parse_FansubAbsoluteNumbering_ReadsSeriesAndEpisode(string path, string series, int episode)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.SeriesName.Should().Be(series);
        result.SeasonNumber.Should().BeNull();
        result.EpisodeNumber.Should().Be(episode);
        result.EndingEpisodeNumber.Should().BeNull();
        result.IsSpecial.Should().BeFalse();
        result.IsAbsolutelyNumbered.Should().BeTrue();
    }

    /// <summary>Absolute episode numbering across seasons in a series folder reads series and absolute episode.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="series">The expected series name.</param>
    /// <param name="seriesYear">The expected series year, or <c>null</c>.</param>
    /// <param name="episode">The expected absolute episode number.</param>
    [Theory]
    [InlineData("Naruto Shippuden/Naruto Shippuden - 500.mkv", "Naruto Shippuden", null, 500)]
    [InlineData("Bleach/Bleach - 366.mkv", "Bleach", null, 366)]
    [InlineData("One Piece/One Piece - 1000.mkv", "One Piece", null, 1000)]
    [InlineData("Dragon Ball Z/Dragon Ball Z - 291.mkv", "Dragon Ball Z", null, 291)]
    [InlineData("Detective Conan/Detective Conan - 1000.mkv", "Detective Conan", null, 1000)]
    [InlineData("Gintama/Gintama - 201.mkv", "Gintama", null, 201)]
    [InlineData("Black Clover/Black Clover - 170.mkv", "Black Clover", null, 170)]
    [InlineData("Fairy Tail/Fairy Tail - 175.mkv", "Fairy Tail", null, 175)]
    [InlineData("Hunter x Hunter (2011)/Hunter x Hunter - 148.mkv", "Hunter x Hunter", 2011, 148)]
    [InlineData("Boruto/Boruto - 293.mkv", "Boruto", null, 293)]
    public void Parse_AbsoluteNumberingAcrossSeasons_ReadsSeriesAndEpisode(string path, string series, int? seriesYear, int episode)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.SeriesName.Should().Be(series);
        result.SeriesYear.Should().Be(seriesYear);
        result.SeasonNumber.Should().BeNull();
        result.EpisodeNumber.Should().Be(episode);
        result.IsSpecial.Should().BeFalse();
        result.IsAbsolutelyNumbered.Should().BeTrue();
    }

    /// <summary>Anime organized with standard season folders and SxxEyy or 1x02 notation reads series, season, and episode.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="series">The expected series name.</param>
    /// <param name="season">The expected season number.</param>
    /// <param name="episode">The expected episode number.</param>
    [Theory]
    [InlineData("Attack on Titan/Season 1/Attack on Titan - S01E05.mkv", "Attack on Titan", 1, 5)]
    [InlineData("Attack on Titan/Attack on Titan - S01E05.mkv", "Attack on Titan", 1, 5)]
    [InlineData("My Hero Academia/Season 5/My Hero Academia - S05E17.mkv", "My Hero Academia", 5, 17)]
    [InlineData("Mob Psycho 100/Mob Psycho 100 - S02E05.mkv", "Mob Psycho 100", 2, 5)]
    [InlineData("Steins Gate/Steins Gate - S01E01.mkv", "Steins Gate", 1, 1)]
    [InlineData("Demon Slayer/Season 2/Demon Slayer - S02E01.mkv", "Demon Slayer", 2, 1)]
    [InlineData("Jujutsu Kaisen/Season 2/Jujutsu Kaisen - S02E05.mkv", "Jujutsu Kaisen", 2, 5)]
    [InlineData("Vinland Saga/Season 1/Vinland Saga - 1x05.mkv", "Vinland Saga", 1, 5)]
    public void Parse_SeasonAndEpisodePatterns_ReadsSeriesSeasonAndEpisode(string path, string series, int season, int episode)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.SeriesName.Should().Be(series);
        result.SeasonNumber.Should().Be(season);
        result.EpisodeNumber.Should().Be(episode);
        result.EndingEpisodeNumber.Should().BeNull();
        result.IsSpecial.Should().BeFalse();
        result.IsAbsolutelyNumbered.Should().BeFalse();
    }

    /// <summary>Anime specials, OVAs in Specials/Season 0 folders, and films organized as season 0 specials read as season zero.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="series">The expected series name.</param>
    /// <param name="episode">The expected episode number in season 0.</param>
    [Theory]
    [InlineData("Cowboy Bebop/Specials/Cowboy Bebop - S00E01 - Knockin on Heavens Door (2001).mkv", "Cowboy Bebop", 1)]
    [InlineData("Demon Slayer/Specials/Demon Slayer - S00E01 - Mugen Train (2020).mkv", "Demon Slayer", 1)]
    [InlineData("Show/Specials/Show - S00E01.mkv", "Show", 1)]
    [InlineData("Show/Specials/01 - OVA.mkv", "Show", 1)]
    [InlineData("Show/Specials/Show - 01.mkv", "Show", 1)]
    [InlineData("Show/Season 0/Show - S00E01.mkv", "Show", 1)]
    [InlineData("Show/Season 0/Show - 01.mkv", "Show", 1)]
    [InlineData("Show/Season 00/Show - S00E02.mkv", "Show", 2)]
    public void Parse_SpecialsAndSeasonZero_IsSeasonZeroSpecial(string path, string series, int episode)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.SeriesName.Should().Be(series);
        result.SeasonNumber.Should().Be(0);
        result.EpisodeNumber.Should().Be(episode);
        result.IsSpecial.Should().BeTrue();
        result.IsAbsolutelyNumbered.Should().BeFalse();
    }

    /// <summary>Dual-audio, multi-audio, and multi-sub tags in brackets do not interfere with episode detection.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="series">The expected series name.</param>
    /// <param name="season">The expected season number, or <c>null</c> if absolutely numbered.</param>
    /// <param name="episode">The expected episode number.</param>
    [Theory]
    [InlineData("[Group] Show - 01 [Dual-Audio][1080p].mkv", "Show", null, 1)]
    [InlineData("[Group] Show - 01 [Dual Audio] [1080p].mkv", "Show", null, 1)]
    [InlineData("Show/Show - S01E01 [Dual-Audio].mkv", "Show", 1, 1)]
    [InlineData("Show/Show - 01 [Dual Audio].mkv", "Show", null, 1)]
    [InlineData("[Group] Show - 01 [Multi-Subs][Dual-Audio].mkv", "Show", null, 1)]
    public void Parse_DualAudioAndMediaTags_PreservesEpisodeInformation(string path, string series, int? season, int episode)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.SeriesName.Should().Be(series);
        result.SeasonNumber.Should().Be(season);
        result.EpisodeNumber.Should().Be(episode);
        result.IsSpecial.Should().BeFalse();
    }

    /// <summary>Multi-episode files with season notation read the starting and ending episode numbers.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="series">The expected series name.</param>
    /// <param name="season">The expected season number.</param>
    /// <param name="episode">The expected starting episode number.</param>
    /// <param name="ending">The expected ending episode number.</param>
    [Theory]
    [InlineData("Show/Show - S01E01-E02.mkv", "Show", 1, 1, 2)]
    [InlineData("Show/Season 1/Show - S01E01-E02.mkv", "Show", 1, 1, 2)]
    [InlineData("Show/Season 1/Show S01E01-02.mkv", "Show", 1, 1, 2)]
    [InlineData("Show/Season 2/Show - 02x01-02.mkv", "Show", 2, 1, 2)]
    public void Parse_MultiEpisodeFiles_ReadsEpisodeRange(string path, string series, int season, int episode, int ending)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.SeriesName.Should().Be(series);
        result.SeasonNumber.Should().Be(season);
        result.EpisodeNumber.Should().Be(episode);
        result.EndingEpisodeNumber.Should().Be(ending);
    }

    /// <summary>Version and revision tags (<c>v2</c>, <c>v3</c>) on episode files are ignored and the episode number is extracted.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="series">The expected series name.</param>
    /// <param name="season">The expected season number, or <c>null</c> if absolutely numbered.</param>
    /// <param name="episode">The expected episode number.</param>
    [Theory]
    [InlineData("[Group] Show - 01v2 [1080p].mkv", "Show", null, 1)]
    [InlineData("[Group] Show - 01v3 [1080p].mkv", "Show", null, 1)]
    [InlineData("Show/Show - 01v2.mkv", "Show", null, 1)]
    [InlineData("Show/Show - S01E01v2.mkv", "Show", 1, 1)]
    [InlineData("Show/Season 1/Show - S01E01v2.mkv", "Show", 1, 1)]
    public void Parse_VersionTags_ReadsEpisodeNumber(string path, string series, int? season, int episode)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.SeriesName.Should().Be(series);
        result.SeasonNumber.Should().Be(season);
        result.EpisodeNumber.Should().Be(episode);
    }

    /// <summary>
    /// GAPS #38 (VID-T1 rows 1 to 5): fansub names keep their punctuation: <c>'</c>, <c>!</c>, <c>;</c> and <c>.</c> are part of
    /// the series name, and so is a hyphen inside it.
    /// </summary>
    /// <param name="path">The relative path of the fansub release.</param>
    /// <param name="series">The expected series name.</param>
    [Theory]
    [InlineData("[SubsPlease] Frieren - Beyond Journey's End - 01 (1080p) [ABCD1234].mkv", "Frieren - Beyond Journey's End")]
    [InlineData("[Coalgirls] Toradora! - 01 (1920x1080 Blu-Ray FLAC) [12345678].mkv", "Toradora!")]
    [InlineData("[Nep_Nep] Bocchi the Rock! - 01 [1080p].mkv", "Bocchi the Rock!")]
    [InlineData("[Commie] Steins;Gate - 01 [BD 720p AAC] [12345678].mkv", "Steins;Gate")]
    [InlineData("[SubsPlease] Kaiju No. 8 - 01 (1080p).mkv", "Kaiju No. 8")]
    public void Parse_FansubTitlePunctuation_KeepsTheSeriesName(string path, string series)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.SeriesName.Should().Be(series);
        result.EpisodeNumber.Should().Be(1);
        result.SeasonNumber.Should().BeNull();
    }

    /// <summary>GAPS #38 (rows 6 to 8): a version after the number, and a hyphenated range of absolute numbers.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="series">The expected series name.</param>
    /// <param name="episode">The expected first episode.</param>
    /// <param name="ending">The expected last episode, or <c>null</c>.</param>
    [Theory]
    [InlineData("Show - 01v2.mkv", "Show", 1, null)]
    [InlineData("[Group] Show - 01-02 [1080p].mkv", "Show", 1, 2)]
    [InlineData("Show/Show - 01-02.mkv", "Show", 1, 2)]
    [InlineData("[Group] Show - 05v2-06 [720p].mkv", "Show", 5, 6)]
    [InlineData("[Group] Show - 12-1080p.mkv", "Show", 12, null)]
    public void Parse_VersionAndRange_ReadsAbsoluteNumbers(string path, string series, int episode, int? ending)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.SeriesName.Should().Be(series);
        result.SeasonNumber.Should().BeNull();
        result.EpisodeNumber.Should().Be(episode);
        result.EndingEpisodeNumber.Should().Be(ending);
    }

    /// <summary>GAPS #38 (rows 9 to 12): OVA, OAD and ONA folders, and the markers <c>OVA 01</c> and <c>SP01</c>, are season 0.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="episode">The expected episode (the special's number).</param>
    [Theory]
    [InlineData("Show/OVAs/Show - 01.mkv", 1)]
    [InlineData("Show/OVA/Show - 02.mkv", 2)]
    [InlineData("Show/OADs/Show - 03.mkv", 3)]
    [InlineData("Show/ONA/Show - 04.mkv", 4)]
    [InlineData("Show/OVAs/Show - OVA 01.mkv", 1)]
    [InlineData("Show/Specials/[Group] Show - SP01 [1080p].mkv", 1)]
    [InlineData("Show/Specials/Show - OVA 1.mkv", 1)]
    [InlineData("Show/[Group] Show - SP02 [1080p].mkv", 2)]
    [InlineData("Show/Show - OVA2.mkv", 2)]
    [InlineData("Show/Show OAD 03 (BD 1080p).mkv", 3)]
    public void Parse_OvaAndSpecialMarkers_AreSeasonZero(string path, int episode)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.SeriesName.Should().Be("Show");
        result.SeasonNumber.Should().Be(0);
        result.IsSpecial.Should().BeTrue();
        result.EpisodeNumber.Should().Be(episode);
    }

    /// <summary>GAPS #38: a marker word is no special when the name spells out a season and episode, or when there is no series folder, or only part of a word.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="season">The expected season, or <c>null</c>.</param>
    [Theory]
    [InlineData("Show/Show S01E02 OVA 5.mkv", 1)]
    [InlineData("Show/Show Sports 3.mkv", null)]
    [InlineData("Show/Show - 04 Spirit.mkv", null)]
    public void Parse_MarkerNotApplicable_IsNotSeasonZero(string path, int? season)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.SeasonNumber.Should().Be(season);
    }

    /// <summary>GAPS #38 (row 13): a file with no episode number in a series folder is not an episode.</summary>
    [Fact]
    public void Parse_FilmWithoutEpisodeNumber_IsNotAnEpisode()
    {
        TvPathParser.Parse("Cowboy Bebop/Cowboy Bebop - Knockin' on Heaven's Door (2001).mkv").Should().BeNull();
    }

    /// <summary>GAPS #38 (rows 14, 15): <c>Movie 3</c> counts films, and an absolute <c>0</c> is no episode.</summary>
    /// <param name="path">The relative path.</param>
    [Theory]
    [InlineData("Made in Abyss/Made in Abyss Movie 3 - Dawn of the Deep Soul (2020).mkv")]
    [InlineData("Show/Show Film 02.mkv")]
    [InlineData("Show/Show - Gekijouban 1 [1080p].mkv")]
    [InlineData("Jujutsu Kaisen/Jujutsu Kaisen 0 (2021).mkv")]
    public void Parse_FilmInSeriesFolder_IsNotAnEpisode(string path)
    {
        TvPathParser.Parse(path).Should().BeNull();
    }

    /// <summary>GAPS #38: a movie number does not hide an episode of the same number in a season, and episode 0 of a season stays.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="season">The expected season.</param>
    /// <param name="episode">The expected episode.</param>
    [Theory]
    [InlineData("Show/Season 1/Show - Movie 3 - S01E03.mkv", 1, 3)]
    [InlineData("Show/Season 1/Show - 00.mkv", 1, 0)]
    public void Parse_MovieWordWithSeason_StaysAnEpisode(string path, int season, int episode)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.SeasonNumber.Should().Be(season);
        result.EpisodeNumber.Should().Be(episode);
    }

    /// <summary>GAPS #38 (row 16): three or four digits between hyphens are an absolute episode number, not season 1 episode 5.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="series">The expected series name.</param>
    /// <param name="episode">The expected absolute episode.</param>
    [Theory]
    [InlineData("Show/Show - 105 - The Return.mkv", "Show", 105)]
    [InlineData("Cyberpunk - Edgerunners/Cyberpunk - Edgerunners - 1005 - The Return.mkv", "Cyberpunk - Edgerunners", 1005)]
    [InlineData("[Group] Show - 105 - The Return [720p].mkv", "Show", 105)]
    public void Parse_HyphenatedThreeDigitNumber_IsAbsolute(string path, string series, int episode)
    {
        var result = TvPathParser.Parse(path);

        Assert.NotNull(result);
        result.SeriesName.Should().Be(series);
        result.SeasonNumber.Should().BeNull();
        result.EpisodeNumber.Should().Be(episode);
    }

    /// <summary>A bracketed CRC checksum (eight hex digits) is never an episode number; the episode is read from the name or the season folder.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="season">The expected season, or <c>null</c>.</param>
    /// <param name="episode">The expected episode, or <c>null</c> when the path is not an episode.</param>
    [Theory]
    [InlineData("Example Ninja (2002)/Example Ninja Season 2 [Ep 028 - 053]/Example.Ninja.029.[Group][76531556].avi", 2, 29)]
    [InlineData("Example Ninja (2002)/Example Ninja Season 2 [Ep 028 - 053]/Example.Ninja.029.[06662429].avi", 2, 29)]
    [InlineData("Example Ninja (2002)/Example Ninja Season 2 [Ep 028 - 053]/[Group] Example Ninja - 029 [ABCD1234].avi", 2, 29)]
    [InlineData("Example Ninja/Example Ninja [12345678].avi", null, null)]
    [InlineData("Example Ninja/[Group] Example Ninja [ABCD1234].avi", null, null)]
    [InlineData("Example Ninja/[Group][Example Ninja][21][1080p].mkv", null, 21)]
    public void Parse_CrcInBrackets_IsNotTheEpisodeNumber(string path, int? season, int? episode)
    {
        var result = TvPathParser.Parse(path);

        if (episode is null)
        {
            result.Should().BeNull();
            return;
        }

        Assert.NotNull(result);
        result.SeasonNumber.Should().Be(season);
        result.EpisodeNumber.Should().Be(episode);
    }
}
