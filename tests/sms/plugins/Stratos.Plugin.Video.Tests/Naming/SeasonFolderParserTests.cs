// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: test cases carried over to xUnit v3 and AwesomeAssertions, the result object became a nullable season number; the "is a season folder" flag is true exactly when a number is returned, 2026-10-11.
// Derived from: jellyfin/tests/Jellyfin.Naming.Tests/TV/SeasonPathParserTests.cs @ 83d0d0e

using Stratos.Plugin.Video.Naming;

namespace Stratos.Plugin.Video.Tests.Naming;

/// <summary>Season numbers from folder names, in many languages, in a TV library and in a mixed library.</summary>
public sealed class SeasonFolderParserTests
{
    /// <summary>Reads the season of a folder in a TV library (specials and bare numbers allowed).</summary>
    /// <param name="path">The folder path.</param>
    /// <param name="parentPath">The parent folder path.</param>
    /// <param name="seasonNumber">The expected season, or <c>null</c> when it is not a season folder.</param>
    /// <param name="isSeasonDirectory">Whether the folder is a season folder (equal to <paramref name="seasonNumber"/> being set).</param>
    [Theory]
    [InlineData("/Drive/Season 1", "/Drive", 1, true)]
    [InlineData("/Drive/SEASON 1", "/Drive", 1, true)]
    [InlineData("/Drive/Staffel 1", "/Drive", 1, true)]
    [InlineData("/Drive/STAFFEL 1", "/Drive", 1, true)]
    [InlineData("/Drive/Stagione 1", "/Drive", 1, true)]
    [InlineData("/Drive/STAGIONE 1", "/Drive", 1, true)]
    [InlineData("/Drive/sæson 1", "/Drive", 1, true)]
    [InlineData("/Drive/SÆSON 1", "/Drive", 1, true)]
    [InlineData("/Drive/Temporada 1", "/Drive", 1, true)]
    [InlineData("/Drive/TEMPORADA 1", "/Drive", 1, true)]
    [InlineData("/Drive/series 1", "/Drive", 1, true)]
    [InlineData("/Drive/SERIES 1", "/Drive", 1, true)]
    [InlineData("/Drive/Kausi 1", "/Drive", 1, true)]
    [InlineData("/Drive/KAUSI 1", "/Drive", 1, true)]
    [InlineData("/Drive/Säsong 1", "/Drive", 1, true)]
    [InlineData("/Drive/SÄSONG 1", "/Drive", 1, true)]
    [InlineData("/Drive/Seizoen 1", "/Drive", 1, true)]
    [InlineData("/Drive/SEIZOEN 1", "/Drive", 1, true)]
    [InlineData("/Drive/Seasong 1", "/Drive", 1, true)]
    [InlineData("/Drive/SEASONG 1", "/Drive", 1, true)]
    [InlineData("/Drive/Sezon 1", "/Drive", 1, true)]
    [InlineData("/Drive/SEZON 1", "/Drive", 1, true)]
    [InlineData("/Drive/sezona 1", "/Drive", 1, true)]
    [InlineData("/Drive/SEZONA 1", "/Drive", 1, true)]
    [InlineData("/Drive/sezóna 1", "/Drive", 1, true)]
    [InlineData("/Drive/SEZÓNA 1", "/Drive", 1, true)]
    [InlineData("/Drive/Sezonul 1", "/Drive", 1, true)]
    [InlineData("/Drive/SEZONUL 1", "/Drive", 1, true)]
    [InlineData("/Drive/시즌 1", "/Drive", 1, true)]
    [InlineData("/Drive/シーズン 1", "/Drive", 1, true)]
    [InlineData("/Drive/сезон 1", "/Drive", 1, true)]
    [InlineData("/Drive/Сезон 1", "/Drive", 1, true)]
    [InlineData("/Drive/СЕЗОН 1", "/Drive", 1, true)]
    [InlineData("/Drive/Season 10", "/Drive", 10, true)]
    [InlineData("/Drive/Season 100", "/Drive", 100, true)]
    [InlineData("/Drive/s1", "/Drive", 1, true)]
    [InlineData("/Drive/S1", "/Drive", 1, true)]
    [InlineData("/Drive/Season 2", "/Drive", 2, true)]
    [InlineData("/Drive/Season 02", "/Drive", 2, true)]
    [InlineData("/Drive/Seinfeld/S02", "/Seinfeld", 2, true)]
    [InlineData("/Drive/Seinfeld/2", "/Seinfeld", 2, true)]
    [InlineData("/Drive/Seinfeld Season 2", "/Drive", null, false)]
    [InlineData("/Drive/Season 2009", "/Drive", 2009, true)]
    [InlineData("/Drive/Season1", "/Drive", 1, true)]
    [InlineData("The Wonder Years/The.Wonder.Years.S04.PDTV.x264-JCH", "/The Wonder Years", 4, true)]
    [InlineData("/Drive/Season 7 (2016)", "/Drive", 7, true)]
    [InlineData("/Drive/Staffel 7 (2016)", "/Drive", 7, true)]
    [InlineData("/Drive/Stagione 7 (2016)", "/Drive", 7, true)]
    [InlineData("/Drive/Stargate SG-1/Season 1", "/Drive/Stargate SG-1", 1, true)]
    [InlineData("/Drive/Stargate SG-1/Stargate SG-1 Season 1", "/Drive/Stargate SG-1", 1, true)]
    [InlineData("/Drive/Season (8)", "/Drive", null, false)]
    [InlineData("/Drive/3.Staffel", "/Drive", 3, true)]
    [InlineData("/Drive/s06e05", "/Drive", null, false)]
    [InlineData("/Drive/The.Legend.of.Condor.Heroes.2017.V2.web-dl.1080p.h264.aac-hdctv", "/Drive", null, false)]
    [InlineData("/Drive/extras", "/Drive", 0, true)]
    [InlineData("/Drive/EXTRAS", "/Drive", 0, true)]
    [InlineData("/Drive/specials", "/Drive", 0, true)]
    [InlineData("/Drive/SPECIALS", "/Drive", 0, true)]
    [InlineData("/Drive/Episode 1 Season 2", "/Drive", null, false)]
    [InlineData("/Drive/Episode 1 SEASON 2", "/Drive", null, false)]
    [InlineData("/media/YouTube/Devyn Johnston/2024-01-24 4070 Ti SUPER in under 7 minutes", "/media/YouTube/Devyn Johnston", null, false)]
    [InlineData("/media/YouTube/Devyn Johnston/2025-01-28 5090 vs 2 SFF Cases", "/media/YouTube/Devyn Johnston", null, false)]
    [InlineData("/Drive/202401244070", "/Drive", null, false)]
    [InlineData("/Drive/Drive.S01.2160p.WEB-DL.DDP5.1.H.265-XXXX", "/Drive", 1, true)]
    [InlineData("The Wonder Years/The.Wonder.Years.S04.1080p.PDTV.x264-JCH", "/The Wonder Years", 4, true)]
    [InlineData("The Wonder Years/[The.Wonder.Years.S04.1080p.PDTV.x264-JCH]", "/The Wonder Years", 4, true)]
    [InlineData("The Wonder Years/The.Wonder.Years [S04][1080p.PDTV.x264-JCH]", "/The Wonder Years", 4, true)]
    [InlineData("The Wonder Years/The Wonder Years Season 01 1080p", "/The Wonder Years", 1, true)]
    public void GetSeasonNumber_TvLibrary_ReadsSeasonFolder(string path, string? parentPath, int? seasonNumber, bool isSeasonDirectory)
    {
        var result = SeasonFolderParser.GetSeasonNumber(path, parentPath, supportSpecialAliases: true, supportNumericSeasonFolders: true);

        result.Should().Be(seasonNumber);
        (result is not null).Should().Be(isSeasonDirectory);
    }

    /// <summary>In a mixed library a movie folder named with a number ("300 Collection/1") is not a season.</summary>
    /// <param name="path">The folder path.</param>
    /// <param name="parentPath">The parent folder path.</param>
    /// <param name="seasonNumber">The expected season, or <c>null</c> when it is not a season folder.</param>
    /// <param name="isSeasonDirectory">Whether the folder is a season folder (equal to <paramref name="seasonNumber"/> being set).</param>
    [Theory]
    [InlineData("/Drive/300 Collection/300 (2006)", "/Drive/300 Collection", null, false)]
    [InlineData("/Drive/300 Collection/300 Rise of an Empire", "/Drive/300 Collection", null, false)]
    [InlineData("/Drive/300 Collection/1", "/Drive/300 Collection", null, false)]
    [InlineData("/Drive/300 Collection/300 Disc 1", "/Drive/300 Collection", null, false)]
    [InlineData("/Drive/28 Years Later Collection/28 Days Later", "/Drive/28 Years Later Collection", null, false)]
    [InlineData("/Drive/28 Years Later Collection/28 Weeks Later (2007)", "/Drive/28 Years Later Collection", null, false)]
    [InlineData("/Drive/28 Years Later Collection/28 Years Later 2025", "/Drive/28 Years Later Collection", null, false)]
    [InlineData("/Drive/300 Collection/Season 1", "/Drive/300 Collection", 1, true)]
    [InlineData("/Drive/28 Years Later Collection/Season 01", "/Drive/28 Years Later Collection", 1, true)]
    [InlineData("/Drive/300 Collection/S01", "/Drive/300 Collection", 1, true)]
    [InlineData("/Drive/300 Collection/S1", "/Drive/300 Collection", 1, true)]
    public void GetSeasonNumber_MixedLibrary_NeedsASeasonKeyword(string path, string? parentPath, int? seasonNumber, bool isSeasonDirectory)
    {
        var result = SeasonFolderParser.GetSeasonNumber(path, parentPath, supportSpecialAliases: false, supportNumericSeasonFolders: false);

        result.Should().Be(seasonNumber);
        (result is not null).Should().Be(isSeasonDirectory);
    }

    /// <summary>A parent folder whose name is only separators or brackets cleans to nothing and is ignored instead of throwing (SEC-03.0).</summary>
    /// <param name="parentPath">The parent folder.</param>
    [Theory]
    [InlineData("/Show/-")]
    [InlineData("/Show/_")]
    [InlineData("/Show/[]")]
    [InlineData("/Show/. -")]
    public void GetSeasonNumber_ParentCleansToNothing_ReadsTheFolderAlone(string parentPath)
    {
        var result = SeasonFolderParser.GetSeasonNumber(parentPath + "/3", parentPath, supportSpecialAliases: true, supportNumericSeasonFolders: true);

        result.Should().Be(3);
    }

    /// <summary>GAPS #38: OVA, OAD and ONA folders are season 0 in a TV library, and not in a mixed one.</summary>
    /// <param name="folder">The folder name.</param>
    [Theory]
    [InlineData("OVA")]
    [InlineData("OVAs")]
    [InlineData("OAD")]
    [InlineData("ONAs")]
    [InlineData("Specials")]
    public void GetSeasonNumber_OvaFolder_IsSeasonZeroInATvLibrary(string folder)
    {
        SeasonFolderParser.GetSeasonNumber("/Show/" + folder, "/Show", supportSpecialAliases: true, supportNumericSeasonFolders: true).Should().Be(0);
        SeasonFolderParser.GetSeasonNumber("/Show/" + folder, "/Show", supportSpecialAliases: false, supportNumericSeasonFolders: false).Should().BeNull();
    }

    /// <summary>GAPS #51: a season keyword anywhere in the name gives the season; a title word that only looks like one does not.</summary>
    /// <param name="folder">The folder name.</param>
    /// <param name="season">The expected season, or <c>null</c>.</param>
    [Theory]
    [InlineData("Naruto Season 1 [Ep 001 - 027]", 1)]
    [InlineData("Naruto Season 12 [Ep 300 - 330]", 12)]
    [InlineData("Show - 2nd Season (BD 1080p)", 2)]
    [InlineData("Show Staffel 3", 3)]
    [InlineData("Show.Season.4.720p", 4)]
    [InlineData("Seasoned 2", null)]
    [InlineData("The Series 5 Collection", null)]
    [InlineData("Show [Ep 001 - 027]", null)]
    public void GetEmbeddedSeasonNumber_FolderName_ReadsTheSeason(string folder, int? season)
    {
        SeasonFolderParser.GetEmbeddedSeasonNumber("Show/" + folder).Should().Be(season);
    }
}
