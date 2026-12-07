// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: test cases carried over to xUnit v3 and AwesomeAssertions, SeriesPathParser and SeriesResolver cases both run against the merged parser, 2026-10-11.
// Derived from: jellyfin/tests/Jellyfin.Naming.Tests/TV/SeriesPathParserTest.cs @ 83d0d0e
// Derived from: jellyfin/tests/Jellyfin.Naming.Tests/TV/SeriesResolverTests.cs @ 83d0d0e

using Stratos.Plugin.Video.Naming;

namespace Stratos.Plugin.Video.Tests.Naming;

/// <summary>Series names from series folder names, with release tags and season markers removed. The four <c>The.Show…</c> cases of Jellyfin's SeriesPathParser table expect "The Show" here, because the merged parser also applies SeriesResolver's dots-to-spaces step.</summary>
public sealed class SeriesNameParserTests
{
    /// <summary>A series folder name becomes the series name.</summary>
    /// <param name="path">The folder path.</param>
    /// <param name="name">The expected series name.</param>
    [Theory]
    [InlineData("The.Show.S01", "The Show")]
    [InlineData("/The.Show.S01", "The Show")]
    [InlineData("/some/place/The.Show.S01", "The Show")]
    [InlineData("/something/The.Show.S01", "The Show")]
    [InlineData("The Show Season 10", "The Show")]
    [InlineData("The Show S01E01", "The Show")]
    [InlineData("The Show S01E01 Episode", "The Show")]
    [InlineData("/something/The Show/Season 1", "The Show")]
    [InlineData("/something/The Show/S01", "The Show")]
    [InlineData("Kaiju No. 8", "Kaiju No. 8")]
    [InlineData("Dr. Stone S01", "Dr. Stone")]
    public void Parse_SeriesFolder_ReturnsSeriesName(string path, string name)
    {
        SeriesNameParser.Parse(path).Name.Should().Be(name);
    }

    /// <summary>A name made of dots, underscores, tags, and a season is cleaned to the series name.</summary>
    /// <param name="path">The folder path.</param>
    /// <param name="name">The expected series name.</param>
    [Theory]
    [InlineData("The.Show.S01", "The Show")]
    [InlineData("The.Show.S01.COMPLETE", "The Show")]
    [InlineData("S.H.O.W.S01", "S.H.O.W")]
    [InlineData("The.Show.P.I.S01", "The Show P.I")]
    [InlineData("The_Show_Season_1", "The Show")]
    [InlineData("/something/The_Show/Season 10", "The Show")]
    [InlineData("The Show", "The Show")]
    [InlineData("/some/path/The Show", "The Show")]
    [InlineData("/some/path/The Show s02e10 720p hdtv", "The Show")]
    [InlineData("/some/path/The Show s02e10 the episode 720p hdtv", "The Show")]
    [InlineData("/some/path/1923 (2022)", "1923")]
    [InlineData("/some/path/Marvel's Agents of S.H.I.E.L.D.", "Marvel's Agents of S.H.I.E.L.D.")]
    [InlineData("Marvel's.Agents.of.S.H.I.E.L.D.", "Marvel's Agents of S.H.I.E.L.D.")]
    [InlineData("The.Show.S.H.O.W", "The Show S.H.O.W")]
    [InlineData("/some/path/Dawson's Creek", "Dawson's Creek")]
    [InlineData("/media/Bunker.S03.1080p.PULSAR.WEB-DL.DDP5.1.Atmos.H.264-showWEB", "Bunker")]
    [InlineData("/media/Outer.Colony.S01.1080p.NOVA.WEB-DL.DDP5.1.H.264.HUN.ENG-QUASAR", "Outer Colony")]
    public void Parse_ReleaseFolder_ReturnsCleanSeriesName(string path, string name)
    {
        SeriesNameParser.Parse(path).Name.Should().Be(name);
    }

    /// <summary>A resolution like 1280x720 is not a season and an episode, so it does not name a series.</summary>
    /// <param name="path">The folder path.</param>
    [Theory]
    [InlineData("/media/Jujutsu Kaisen (BD_1280x720)")]
    [InlineData("/media/Show.1920x1080.BluRay")]
    public void HasSeriesNameBeforeSeason_ResolutionPattern_IsFalse(string path)
    {
        SeriesNameParser.HasSeriesNameBeforeSeason(path).Should().BeFalse();
    }

    /// <summary>A year in brackets is split off the series name.</summary>
    [Fact]
    public void Parse_FolderWithYear_ReturnsNameAndYear()
    {
        var result = SeriesNameParser.Parse("Foo (2019)");

        result.Name.Should().Be("Foo");
        result.Year.Should().Be(2019);
    }

    /// <summary>The folder name as the library holds it (GAPS 131): a bracket is missing, and the year is still read as the year.</summary>
    [Theory]
    [InlineData("Long Way Up 2020)", "Long Way Up", 2020)]
    [InlineData("Long Way Up (2020", "Long Way Up", 2020)]
    [InlineData("Long Way Up (2020)", "Long Way Up", 2020)]
    [InlineData("/library/Long Way Up 2020)", "Long Way Up", 2020)]
    public void Parse_BrokenYearBracket_ReadsTheYear(string path, string name, int year)
    {
        var result = SeriesNameParser.Parse(path);

        result.Name.Should().Be(name);
        result.Year.Should().Be(year);
    }

    /// <summary>A numeric title keeps its number: only a year in brackets (or with one bracket) is a year (GAPS 131).</summary>
    /// <param name="path">The folder name.</param>
    /// <param name="name">The expected title.</param>
    /// <param name="year">The expected year, or <c>null</c>.</param>
    [Theory]
    [InlineData("1883 (2021)", "1883", 2021)]
    [InlineData("Blade Runner 2049", "Blade Runner 2049", null)]
    [InlineData("Space 1999", "Space 1999", null)]
    public void Parse_NumericTitle_KeepsTheNumberInTheTitle(string path, string name, int? year)
    {
        var result = SeriesNameParser.Parse(path);

        result.Name.Should().Be(name);
        result.Year.Should().Be(year);
    }
}
