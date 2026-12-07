// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: test cases carried over to xUnit v3 and AwesomeAssertions, expectations unchanged unless noted, 2026-10-11.
// Derived from: jellyfin/tests/Jellyfin.Naming.Tests/TV/EpisodePathParserTest.cs @ 83d0d0e
// Derived from: jellyfin/tests/Jellyfin.Naming.Tests/TV/EpisodeNumberTests.cs @ 83d0d0e
// Derived from: jellyfin/tests/Jellyfin.Naming.Tests/TV/MultiEpisodeTests.cs @ 83d0d0e
// Derived from: jellyfin/tests/Jellyfin.Naming.Tests/TV/SeasonNumberTests.cs @ 83d0d0e
// Derived from: jellyfin/tests/Jellyfin.Naming.Tests/TV/SimpleEpisodeTests.cs @ 83d0d0e
// Derived from: jellyfin/tests/Jellyfin.Naming.Tests/TV/DailyEpisodeTests.cs @ 83d0d0e
// Derived from: jellyfin/tests/Jellyfin.Naming.Tests/TV/AbsoluteEpisodeNumberTests.cs @ 83d0d0e
// Derived from: jellyfin/tests/Jellyfin.Naming.Tests/TV/EpisodeNumberWithoutSeasonTests.cs @ 83d0d0e

using Stratos.Plugin.Video.Naming;

namespace Stratos.Plugin.Video.Tests.Naming;

/// <summary>
/// The episode expressions against the Jellyfin test table: season, episode, series name, multi-episode ranges,
/// daily shows, and absolute numbering. One case per <c>InlineData</c>.
/// </summary>
public sealed class EpisodePathParserTests
{
    /// <summary>The series name, season, and episode of a path (series name, season and episode as in Jellyfin's table).</summary>
    /// <param name="path">The path.</param>
    /// <param name="isDirectory">Whether the path is a folder.</param>
    /// <param name="series">The expected series name.</param>
    /// <param name="season">The expected season.</param>
    /// <param name="episode">The expected episode.</param>
    [Theory]
    [InlineData("/media/Foo/Foo-S01E01", true, "Foo", 1, 1)]
    [InlineData("/media/Foo - S04E011", true, "Foo", 4, 11)]
    [InlineData("/media/Foo/Foo s01x01", true, "Foo", 1, 1)]
    [InlineData("/media/Foo (2019)/Season 4/Foo (2019).S04E03", true, "Foo (2019)", 4, 3)]
    [InlineData(@"D:\media\Foo\Foo-S01E01", true, "Foo", 1, 1)]
    [InlineData(@"D:\media\Foo - S04E011", true, "Foo", 4, 11)]
    [InlineData(@"D:\media\Foo\Foo s01x01", true, "Foo", 1, 1)]
    [InlineData(@"D:\media\Foo (2019)\Season 4\Foo (2019).S04E03", true, "Foo (2019)", 4, 3)]
    [InlineData("/Season 2/Elementary - 02x03-04-15 - Ep Name.mp4", false, "Elementary", 2, 3)]
    [InlineData("/Season 1/seriesname S01E02 blah.avi", false, "seriesname", 1, 2)]
    [InlineData("/Running Man/Running Man S2017E368.mkv", false, "Running Man", 2017, 368)]
    [InlineData("/Season 1/seriesname 01x02 blah.avi", false, "seriesname", 1, 2)]
    [InlineData("/Season 25/The Simpsons.S25E09.Steal this episode.mp4", false, "The Simpsons", 25, 9)]
    [InlineData("/Season 1/seriesname S01x02 blah.avi", false, "seriesname", 1, 2)]
    [InlineData("/Season 2/Elementary - 02x03 - 02x04 - 02x15 - Ep Name.mp4", false, "Elementary", 2, 3)]
    [InlineData("/Season 1/seriesname S01xE02 blah.avi", false, "seriesname", 1, 2)]
    [InlineData("/Season 02/Elementary - 02x03 - x04 - x15 - Ep Name.mp4", false, "Elementary", 2, 3)]
    [InlineData("/Season 02/Elementary - 02x03x04x15 - Ep Name.mp4", false, "Elementary", 2, 3)]
    [InlineData("/Season 02/Elementary - 02x03-E15 - Ep Name.mp4", false, "Elementary", 2, 3)]
    [InlineData("/Season 1/Elementary - S01E23-E24-E26 - The Woman.mp4", false, "Elementary", 1, 23)]
    [InlineData("/The Wonder Years/The.Wonder.Years.S04.PDTV.x264-JCH/The Wonder Years s04e07 Christmas Party NTSC PDTV.avi", false, "The Wonder Years", 4, 7)]
    [InlineData("/The.Sopranos/Season 3/The Sopranos Season 3 Episode 09 - The Telltale Moozadell.avi", false, "The Sopranos", 3, 9)]
    public void Parse_EpisodePath_FindsSeriesSeasonAndEpisode(string path, bool isDirectory, string series, int season, int episode)
    {
        var result = EpisodePathParser.Parse(path, isDirectory);

        Assert.NotNull(result);
        result.SeriesName.Should().Be(series);
        result.SeasonNumber.Should().Be(season);
        result.EpisodeNumber.Should().Be(episode);
    }

    /// <summary>The episode number of a path.</summary>
    /// <param name="path">The path.</param>
    /// <param name="expected">The expected episode number.</param>
    [Theory]
    [InlineData("Season 21/One Piece 1001", 1001)]
    [InlineData("Watchmen (2019)/Watchmen 1x03 [WEBDL-720p][EAC3 5.1][h264][-TBS] - She Was Killed by Space Junk.mkv", 3)]
    [InlineData("The Daily Show/The Daily Show 25x22 - [WEBDL-720p][AAC 2.0][x264] Noah Baumbach-TBS.mkv", 22)]
    [InlineData("Castle Rock 2x01 Que el rio siga su curso [WEB-DL HULU 1080p h264 Dual DD5.1 Subs].mkv", 1)]
    [InlineData("After Life 1x06 Episodio 6 [WEB-DL NF 1080p h264 Dual DD 5.1 Sub].mkv", 6)]
    [InlineData("Season 02/S02E03 blah.avi", 3)]
    [InlineData("Season 2/02x03 - 02x04 - 02x15 - Ep Name.mp4", 3)]
    [InlineData("Season 02/02x03 - x04 - x15 - Ep Name.mp4", 3)]
    [InlineData("Season 1/01x02 blah.avi", 2)]
    [InlineData("Season 1/S01x02 blah.avi", 2)]
    [InlineData("Season 1/S01E02 blah.avi", 2)]
    [InlineData("Season 2/Elementary - 02x03-04-15 - Ep Name.mp4", 3)]
    [InlineData("Season 1/S01xE02 blah.avi", 2)]
    [InlineData("Season 1/seriesname S01E02 blah.avi", 2)]
    [InlineData("Season 2/Episode - 16.avi", 16)]
    [InlineData("Season 2/Episode 16.avi", 16)]
    [InlineData("Season 2/Episode 16 - Some Title.avi", 16)]
    [InlineData("Season 2/16 Some Title.avi", 16)]
    [InlineData("Season 2/16 - 12 Some Title.avi", 16)]
    [InlineData("Season 2/7 - 12 Angry Men.avi", 7)]
    [InlineData("Season 1/seriesname 01x02 blah.avi", 2)]
    [InlineData("Season 25/The Simpsons.S25E09.Steal this episode.mp4", 9)]
    [InlineData("Season 1/seriesname S01x02 blah.avi", 2)]
    [InlineData("Season 2/Elementary - 02x03 - 02x04 - 02x15 - Ep Name.mp4", 3)]
    [InlineData("Season 1/seriesname S01xE02 blah.avi", 2)]
    [InlineData("Season 02/Elementary - 02x03 - x04 - x15 - Ep Name.mp4", 3)]
    [InlineData("Season 02/Elementary - 02x03x04x15 - Ep Name.mp4", 3)]
    [InlineData("Season 2/02x03-04-15 - Ep Name.mp4", 3)]
    [InlineData("Season 02/02x03-E15 - Ep Name.mp4", 3)]
    [InlineData("Season 02/Elementary - 02x03-E15 - Ep Name.mp4", 3)]
    [InlineData("Season 1/Elementary - S01E23-E24-E26 - The Woman.mp4", 23)]
    [InlineData("Season 2009/S2009E23-E24-E26 - The Woman.mp4", 23)]
    [InlineData("Season 2009/2009x02 blah.avi", 2)]
    [InlineData("Season 2009/S2009x02 blah.avi", 2)]
    [InlineData("Season 2009/S2009E02 blah.avi", 2)]
    [InlineData("Season 2009/seriesname 2009x02 blah.avi", 2)]
    [InlineData("Season 2009/Elementary - 2009x03x04x15 - Ep Name.mp4", 3)]
    [InlineData("Season 2009/2009x03x04x15 - Ep Name.mp4", 3)]
    [InlineData("Season 2009/Elementary - 2009x03-E15 - Ep Name.mp4", 3)]
    [InlineData("Season 2009/S2009xE02 blah.avi", 2)]
    [InlineData("Season 2009/Elementary - S2009E23-E24-E26 - The Woman.mp4", 23)]
    [InlineData("Season 2009/seriesname S2009xE02 blah.avi", 2)]
    [InlineData("Season 2009/2009x03-E15 - Ep Name.mp4", 3)]
    [InlineData("Season 2009/seriesname S2009E02 blah.avi", 2)]
    [InlineData("Season 2009/2009x03 - 2009x04 - 2009x15 - Ep Name.mp4", 3)]
    [InlineData("Season 2009/2009x03 - x04 - x15 - Ep Name.mp4", 3)]
    [InlineData("Season 2009/seriesname S2009x02 blah.avi", 2)]
    [InlineData("Season 2009/Elementary - 2009x03 - 2009x04 - 2009x15 - Ep Name.mp4", 3)]
    [InlineData("Season 2009/Elementary - 2009x03-04-15 - Ep Name.mp4", 3)]
    [InlineData("Season 2009/2009x03-04-15 - Ep Name.mp4", 3)]
    [InlineData("Season 2009/Elementary - 2009x03 - x04 - x15 - Ep Name.mp4", 3)]
    [InlineData("Season 1/02 - blah-02 a.avi", 2)]
    [InlineData("Season 1/02 - blah.avi", 2)]
    [InlineData("Season 2/02 - blah 14 blah.avi", 2)]
    [InlineData("Season 2/02.avi", 2)]
    [InlineData("Season 2/2. Infestation.avi", 2)]
    [InlineData("The Wonder Years/The.Wonder.Years.S04.PDTV.x264-JCH/The Wonder Years s04e07 Christmas Party NTSC PDTV.avi", 7)]
    [InlineData("Running Man/Running Man S2017E368.mkv", 368)]
    [InlineData("Season 2/[HorribleSubs] Hunter X Hunter - 136 [720p].mkv", 136)] // triple digit episode number
    [InlineData("Log Horizon 2/[HorribleSubs] Log Horizon 2 - 03 [720p].mkv", 3)] // digit in series name
    [InlineData("Season 1/seriesname 05.mkv", 5)] // no hyphen between series name and episode number
    [InlineData("[BBT-RMX] Ranma ½ - 154 [50AC421A].mkv", 154)] // hyphens in the pre-name info, triple digit episode number
    [InlineData("Season 2/Episode 21 - 94 Meetings.mp4", 21)] // Title starts with a number
    [InlineData("/The.Legend.of.Condor.Heroes.2017.V2.web-dl.1080p.h264.aac-hdctv/The.Legend.of.Condor.Heroes.2017.E07.V2.web-dl.1080p.h264.aac-hdctv.mkv", 7)]
    [InlineData("Season 3/The Series Season 3 Episode 9 - The title.avi", 9)]
    [InlineData("Season 3/The Series S3 E9 - The title.avi", 9)]
    [InlineData("Season 3/S003 E009.avi", 9)]
    [InlineData("Season 3/Season 3 Episode 9.avi", 9)]
    [InlineData("[VCB-Studio] Re Zero kara Hajimeru Isekai Seikatsu [21][Ma10p_1080p][x265_flac].mkv", 21)]
    [InlineData("[CASO&Sumisora][Oda_Nobuna_no_Yabou][04][BDRIP][1920x1080][x264_AAC][7620E503].mp4", 4)]
    [InlineData("Case Closed (1996-2007)/Case Closed - 317.mkv", 317)] // triple digit episode number
    [InlineData("Season 2/Hunter X Hunter - 101.mkv", 101)] // triple digit episode number without brackets
    [InlineData("Season 1/Show Name - 1234 [720p].mkv", 1234)] // four digit episode number with quality tag
    public void Parse_EpisodePath_FindsEpisodeNumber(string path, int? expected)
    {
        var result = EpisodePathParser.Parse(path, false);

        Assert.NotNull(result);
        result.EpisodeNumber.Should().Be(expected);
    }

    /// <summary>The last episode of a multi-episode file, or <c>null</c> when it is a single episode.</summary>
    /// <param name="path">The path.</param>
    /// <param name="endingEpisodeNumber">The expected last episode.</param>
    [Theory]
    [InlineData("Season 1/4x01 – 20 Hours in America (1).mkv", null)]
    [InlineData("Season 1/01x02 blah.avi", null)]
    [InlineData("Season 1/S01x02 blah.avi", null)]
    [InlineData("Season 1/S01E02 blah.avi", null)]
    [InlineData("Season 1/S01xE02 blah.avi", null)]
    [InlineData("Season 1/seriesname 01x02 blah.avi", null)]
    [InlineData("Season 1/seriesname S01x02 blah.avi", null)]
    [InlineData("Season 1/seriesname S01E02 blah.avi", null)]
    [InlineData("Season 1/seriesname S01xE02 blah.avi", null)]
    [InlineData("Season 2/02x03 - 04 Ep Name.mp4", null)]
    [InlineData("Season 2/My show name 02x03 - 04 Ep Name.mp4", null)]
    [InlineData("Season 2/Elementary - 02x03 - 02x04 - 02x15 - Ep Name.mp4", 15)]
    [InlineData("Season 2/02x03 - 02x04 - 02x15 - Ep Name.mp4", 15)]
    [InlineData("Season 2/02x03-04-15 - Ep Name.mp4", 15)]
    [InlineData("Season 2/Elementary - 02x03-04-15 - Ep Name.mp4", 15)]
    [InlineData("Season 02/02x03-E15 - Ep Name.mp4", 15)]
    [InlineData("Season 02/Elementary - 02x03-E15 - Ep Name.mp4", 15)]
    [InlineData("Season 02/02x03 - x04 - x15 - Ep Name.mp4", 15)]
    [InlineData("Season 02/Elementary - 02x03 - x04 - x15 - Ep Name.mp4", 15)]
    [InlineData("Season 02/02x03x04x15 - Ep Name.mp4", 15)]
    [InlineData("Season 02/Elementary - 02x03x04x15 - Ep Name.mp4", 15)]
    [InlineData("Season 1/Elementary - S01E23-E24-E26 - The Woman.mp4", 26)]
    [InlineData("Season 1/S01E23-E24-E26 - The Woman.mp4", 26)]
    [InlineData("Season 2009/2009x02 blah.avi", null)]
    [InlineData("Season 2009/S2009x02 blah.avi", null)]
    [InlineData("Season 2009/S2009E02 blah.avi", null)]
    [InlineData("Season 2009/S2009xE02 blah.avi", null)]
    [InlineData("Season 2009/seriesname 2009x02 blah.avi", null)]
    [InlineData("Season 2009/seriesname S2009x02 blah.avi", null)]
    [InlineData("Season 2009/seriesname S2009E02 blah.avi", null)]
    [InlineData("Season 2009/seriesname S2009xE02 blah.avi", null)]
    [InlineData("Season 2009/Elementary - 2009x03 - 2009x04 - 2009x15 - Ep Name.mp4", 15)]
    [InlineData("Season 2009/2009x03 - 2009x04 - 2009x15 - Ep Name.mp4", 15)]
    [InlineData("Season 2009/2009x03-04-15 - Ep Name.mp4", 15)]
    [InlineData("Season 2009/Elementary - 2009x03-04-15 - Ep Name.mp4", 15)]
    [InlineData("Season 2009/2009x03-E15 - Ep Name.mp4", 15)]
    [InlineData("Season 2009/Elementary - 2009x03-E15 - Ep Name.mp4", 15)]
    [InlineData("Season 2009/2009x03 - x04 - x15 - Ep Name.mp4", 15)]
    [InlineData("Season 2009/Elementary - 2009x03 - x04 - x15 - Ep Name.mp4", 15)]
    [InlineData("Season 2009/2009x03x04x15 - Ep Name.mp4", 15)]
    [InlineData("Season 2009/Elementary - 2009x03x04x15 - Ep Name.mp4", 15)]
    [InlineData("Season 2009/Elementary - S2009E23-E24-E26 - The Woman.mp4", 26)]
    [InlineData("Season 2009/S2009E23-E24-E26 - The Woman.mp4", 26)]
    [InlineData("Season 1/02 - blah.avi", null)]
    [InlineData("Season 2/02 - blah 14 blah.avi", null)]
    [InlineData("Season 1/02 - blah-02 a.avi", null)]
    [InlineData("Season 2/02.avi", null)]
    [InlineData("Season 1/02-03 - blah.avi", 3)]
    [InlineData("Season 2/02-04 - blah 14 blah.avi", 4)]
    [InlineData("Season 1/02-05 - blah-02 a.avi", 5)]
    [InlineData("Season 2/02-04.avi", 4)]
    [InlineData("Season 2 /[HorribleSubs] Hunter X Hunter - 136[720p].mkv", null)]
    [InlineData("Season 1/series-s09e14-1080p.mkv", null)]
    [InlineData("Season 1/series-s09e14-720p.mkv", null)]
    [InlineData("Season 1/series-s09e14-720i.mkv", null)]
    [InlineData("Season 1/MOONLIGHTING_s01e01-e04.mkv", 4)]
    [InlineData("Season 1/MOONLIGHTING_s01e01-e04", 4)]
    [InlineData("Season 1/S01E01 The 6-10 to Lubbock [WEBRip-1080p][AV1 Opus].mkv", null)]
    [InlineData("Season 5/S05E23 11-59 [HDTV-1080p][x265 AC3].mkv", null)]
    [InlineData("Season 5/S05E23 11-59 [HDTV-1080p][HEVC AC3].mkv", null)]
    [InlineData("Season 1/S01E01 1-23-45 [Bluray-1080p][AV1 Opus].mkv", null)]
    [InlineData("Season 03/Star Trek Enterprise (2001) - S03E21 - E2 (1080p BluRay x265).mkv", null)]
    [InlineData("Season 02/Series Name (2001) - S02E10 - E5 [WEBRip-1080p].mkv", null)]
    public void Parse_EpisodePath_FindsEndingEpisodeNumber(string path, int? endingEpisodeNumber)
    {
        var result = EpisodePathParser.Parse(path, false);

        Assert.NotNull(result);
        result.EndingEpisodeNumber.Should().Be(endingEpisodeNumber);
    }

    /// <summary>The season number of an episode path; <c>null</c> when the path has none.</summary>
    /// <param name="path">The path.</param>
    /// <param name="expected">The expected season.</param>
    [Theory]
    [InlineData("The Daily Show/The Daily Show 25x22 - [WEBDL-720p][AAC 2.0][x264] Noah Baumbach-TBS.mkv", 25)]
    [InlineData("/Show/Season 02/S02E03 blah.avi", 2)]
    [InlineData("Season 1/seriesname S01x02 blah.avi", 1)]
    [InlineData("Season 1/S01x02 blah.avi", 1)]
    [InlineData("Season 1/seriesname S01xE02 blah.avi", 1)]
    [InlineData("Season 1/01x02 blah.avi", 1)]
    [InlineData("Season 1/S01E02 blah.avi", 1)]
    [InlineData("Season 1/S01xE02 blah.avi", 1)]
    [InlineData("Season 1/seriesname 01x02 blah.avi", 1)]
    [InlineData("Season 1/seriesname S01E02 blah.avi", 1)]
    [InlineData("Season 2/Elementary - 02x03 - 02x04 - 02x15 - Ep Name.mp4", 2)]
    [InlineData("Season 2/02x03 - 02x04 - 02x15 - Ep Name.mp4", 2)]
    [InlineData("Season 2/02x03-04-15 - Ep Name.mp4", 2)]
    [InlineData("Season 2/Elementary - 02x03-04-15 - Ep Name.mp4", 2)]
    [InlineData("Season 02/02x03-E15 - Ep Name.mp4", 2)]
    [InlineData("Season 02/Elementary - 02x03-E15 - Ep Name.mp4", 2)]
    [InlineData("Season 02/02x03 - x04 - x15 - Ep Name.mp4", 2)]
    [InlineData("Season 02/Elementary - 02x03 - x04 - x15 - Ep Name.mp4", 2)]
    [InlineData("Season 02/02x03x04x15 - Ep Name.mp4", 2)]
    [InlineData("Season 02/Elementary - 02x03x04x15 - Ep Name.mp4", 2)]
    [InlineData("Season 1/Elementary - S01E23-E24-E26 - The Woman.mp4", 1)]
    [InlineData("Season 1/S01E23-E24-E26 - The Woman.mp4", 1)]
    [InlineData("Season 25/The Simpsons.S25E09.Steal this episode.mp4", 25)]
    [InlineData("The Simpsons/The Simpsons.S25E09.Steal this episode.mp4", 25)]
    [InlineData("2016/Season s2016e1.mp4", 2016)]
    [InlineData("2016/Season 2016x1.mp4", 2016)]
    [InlineData("Season 2009/2009x02 blah.avi", 2009)]
    [InlineData("Season 2009/S2009x02 blah.avi", 2009)]
    [InlineData("Season 2009/S2009E02 blah.avi", 2009)]
    [InlineData("Season 2009/S2009xE02 blah.avi", 2009)]
    [InlineData("Season 2009/seriesname 2009x02 blah.avi", 2009)]
    [InlineData("Season 2009/seriesname S2009x02 blah.avi", 2009)]
    [InlineData("Season 2009/seriesname S2009E02 blah.avi", 2009)]
    [InlineData("Season 2009/Elementary - 2009x03 - 2009x04 - 2009x15 - Ep Name.mp4", 2009)]
    [InlineData("Season 2009/2009x03 - 2009x04 - 2009x15 - Ep Name.mp4", 2009)]
    [InlineData("Season 2009/2009x03-04-15 - Ep Name.mp4", 2009)]
    [InlineData("Season 2009/Elementary - 2009x03 - x04 - x15 - Ep Name.mp4", 2009)]
    [InlineData("Season 2009/2009x03x04x15 - Ep Name.mp4", 2009)]
    [InlineData("Season 2009/Elementary - 2009x03x04x15 - Ep Name.mp4", 2009)]
    [InlineData("Season 2009/Elementary - S2009E23-E24-E26 - The Woman.mp4", 2009)]
    [InlineData("Season 2009/S2009E23-E24-E26 - The Woman.mp4", 2009)]
    [InlineData("Series/1-12 - The Woman.mp4", 1)]
    [InlineData("Running Man/Running Man S2017E368.mkv", 2017)]
    [InlineData("Case Closed (1996-2007)/Case Closed - 317.mkv", null)]
    public void Parse_EpisodePath_FindsSeasonNumber(string path, int? expected)
    {
        var result = EpisodePathParser.Parse(path, false);

        Assert.NotNull(result);
        result.SeasonNumber.Should().Be(expected);
    }

    /// <summary>Series name, season, episode, and last episode of a path with or without a season.</summary>
    /// <param name="path">The path.</param>
    /// <param name="seriesName">The expected series name (compared ignoring case).</param>
    /// <param name="seasonNumber">The expected season, or <c>null</c>.</param>
    /// <param name="episodeNumber">The expected episode.</param>
    /// <param name="episodeEndNumber">The expected last episode, or <c>null</c>.</param>
    [Theory]
    [InlineData("/server/anything_s01e02.mp4", "anything", 1, 2)]
    [InlineData("/server/anything_s1e2.mp4", "anything", 1, 2)]
    [InlineData("/server/anything_s01.e02.mp4", "anything", 1, 2)]
    [InlineData("/server/anything_102.mp4", "anything", 1, 2)]
    [InlineData("/server/anything_1x02.mp4", "anything", 1, 2)]
    [InlineData("/server/The Walking Dead 4x01.mp4", "The Walking Dead", 4, 1)]
    [InlineData("/server/the_simpsons-s02e01_18536.mp4", "the_simpsons", 2, 1)]
    [InlineData("/server/Temp/S01E02 foo.mp4", "", 1, 2)]
    [InlineData("Series/4x12 - The Woman.mp4", "", 4, 12)]
    [InlineData("Series/LA X, Pt. 1_s06e32.mp4", "LA X, Pt. 1", 6, 32)]
    [InlineData("[Baz-Bar]Foo - [1080p][Multiple Subtitle]/[Baz-Bar] Foo - 05 [1080p][Multiple Subtitle].mkv", "Foo", null, 5)]
    [InlineData("/Foo/The.Series.Name.S01E04.WEBRip.x264-Baz[Bar]/the.series.name.s01e04.webrip.x264-Baz[Bar].mkv", "The.Series.Name", 1, 4)]
    [InlineData("Love.Death.and.Robots.S01.1080p.NF.WEB-DL.DDP5.1.x264-NTG/Love.Death.and.Robots.S01E01.Sonnies.Edge.1080p.NF.WEB-DL.DDP5.1.x264-NTG.mkv", "Love.Death.and.Robots", 1, 1)]
    [InlineData("[YuiSubs] Tensura Nikki - Tensei Shitara Slime Datta Ken/[YuiSubs] Tensura Nikki - Tensei Shitara Slime Datta Ken - 12 (NVENC H.265 1080p).mkv", "Tensura Nikki - Tensei Shitara Slime Datta Ken", null, 12)]
    [InlineData("[Baz-Bar]Foo - 01 - 12[1080p][Multiple Subtitle]/[Baz-Bar] Foo - 05 [1080p][Multiple Subtitle].mkv", "Foo", null, 5)]
    [InlineData("Series/4-12 - The Woman.mp4", "", 4, 12, 12)]
    public void Parse_SimpleEpisodePath_FindsAllParts(string path, string seriesName, int? seasonNumber, int? episodeNumber, int? episodeEndNumber = null)
    {
        var result = EpisodePathParser.Parse(path, false);

        Assert.NotNull(result);
        result.SeasonNumber.Should().Be(seasonNumber);
        result.EpisodeNumber.Should().Be(episodeNumber);
        result.EndingEpisodeNumber.Should().Be(episodeEndNumber);
        result.SeriesName.Should().BeEquivalentTo(seriesName);
        result.IsByDate.Should().BeFalse();
    }

    /// <summary>A daily show is identified by its air date; it has no season and no episode number.</summary>
    /// <param name="path">The path.</param>
    /// <param name="seriesName">The expected series name (compared ignoring case).</param>
    /// <param name="year">The expected year of the air date.</param>
    /// <param name="month">The expected month.</param>
    /// <param name="day">The expected day.</param>
    [Theory]
    [InlineData("/server/anything_1996.11.14.mp4", "anything", 1996, 11, 14)]
    [InlineData("/server/anything_1996-11-14.mp4", "anything", 1996, 11, 14)]
    [InlineData("/server/james.corden.2017.04.20.anne.hathaway.720p.hdtv.x264-crooks.mkv", "james.corden", 2017, 04, 20)]
    [InlineData("/server/ABC News 2018_03_24_19_00_00.mkv", "ABC News", 2018, 03, 24)]
    [InlineData("/server/Jeopardy 2023 07 14 HDTV x264 AC3.mkv", "Jeopardy", 2023, 07, 14)]
    public void Parse_DailyEpisodePath_FindsAirDate(string path, string seriesName, int year, int month, int day)
    {
        var result = EpisodePathParser.Parse(path, false);

        Assert.NotNull(result);
        result.SeasonNumber.Should().BeNull();
        result.EpisodeNumber.Should().BeNull();
        result.Date.Should().Be(new DateOnly(year, month, day));
        result.SeriesName.Should().BeEquivalentTo(seriesName);
    }

    /// <summary>Absolute episode numbers (anime, long-running shows) when only expressions that allow them are tried.</summary>
    /// <param name="path">The path.</param>
    /// <param name="episodeNumber">The expected absolute episode number.</param>
    [Theory]
    [InlineData("The Simpsons/12.avi", 12)]
    [InlineData("The Simpsons/The Simpsons 12.avi", 12)]
    [InlineData("The Simpsons/The Simpsons 82.avi", 82)]
    [InlineData("The Simpsons/The Simpsons 112.avi", 112)]
    [InlineData("The Simpsons/Foo_ep_02.avi", 2)]
    [InlineData("The Simpsons/The Simpsons 889.avi", 889)]
    [InlineData("The Simpsons/The Simpsons 101.avi", 101)]
    public void Parse_AbsoluteNumbering_FindsEpisodeNumber(string path, int episodeNumber)
    {
        var result = EpisodePathParser.Parse(path, false, isNamed: null, isOptimistic: null, supportsAbsoluteNumbers: true);

        Assert.NotNull(result);
        result.EpisodeNumber.Should().Be(episodeNumber);
    }

    /// <summary>The episode number when the path has no season.</summary>
    /// <param name="episodeNumber">The expected episode number.</param>
    /// <param name="path">The path.</param>
    [Theory]
    [InlineData(8, "The Simpsons/The Simpsons.S25E08.Steal this episode.mp4")]
    [InlineData(2, "The Simpsons/The Simpsons - 02 - Ep Name.avi")]
    [InlineData(2, "The Simpsons/02.avi")]
    [InlineData(2, "The Simpsons/02 - Ep Name.avi")]
    [InlineData(2, "The Simpsons/02-Ep Name.avi")]
    [InlineData(2, "The Simpsons/02.EpName.avi")]
    [InlineData(2, "The Simpsons/The Simpsons - 02.avi")]
    [InlineData(2, "The Simpsons/The Simpsons - 02 Ep Name.avi")]
    [InlineData(7, "GJ Club (2013)/GJ Club - 07.mkv")]
    [InlineData(317, "Case Closed (1996-2007)/Case Closed - 317.mkv")]
    public void Parse_PathWithoutSeason_FindsEpisodeNumber(int episodeNumber, string path)
    {
        var result = EpisodePathParser.Parse(path, false);

        Assert.NotNull(result);
        result.EpisodeNumber.Should().Be(episodeNumber);
    }

    /// <summary>Only the named, optimistic expressions are tried when the filters say so.</summary>
    [Fact]
    public void Parse_NamedOptimisticFilter_StillFindsEpisode()
    {
        var result = EpisodePathParser.Parse("/test/01-03.avi", false, isNamed: true, isOptimistic: true);

        Assert.NotNull(result);
        result.EpisodeNumber.Should().Be(1);
        result.EndingEpisodeNumber.Should().Be(3);
    }

    /// <summary>A pixel resolution is not a season and an episode.</summary>
    [Fact]
    public void Parse_PixelResolution_IsNotAnEpisode()
    {
        EpisodePathParser.Parse("Series Special (1920x1080).mkv", false).Should().BeNull();
    }
}
