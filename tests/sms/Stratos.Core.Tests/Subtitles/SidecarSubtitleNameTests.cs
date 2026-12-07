// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Subtitles;

namespace Stratos.Core.Tests.Subtitles;

/// <summary>Tests for <see cref="SidecarSubtitleName"/>, <see cref="LanguageCodes"/> and <see cref="SubtitleTrackIndex"/> (SUB-01).</summary>
public sealed class SidecarSubtitleNameTests
{
    /// <summary>Gets the file names and what they must say, as <c>fileName, video, codec, language, title, forced, sdh, default</c>.</summary>
    public static TheoryData<string, string, string, string?, string?, bool, bool, bool> Names => new()
    {
        { "Movie.srt", "Movie", "subrip", null, null, false, false, false },
        { "Movie.hr.srt", "Movie", "subrip", "hrv", null, false, false, false },
        { "Movie.en.forced.srt", "Movie", "subrip", "eng", null, true, false, false },
        { "Movie.eng.sdh.srt", "Movie", "subrip", "eng", null, false, true, false },
        { "Movie.en.cc.srt", "Movie", "subrip", "eng", null, false, true, false },
        { "Movie.Croatian.srt", "Movie", "subrip", "hrv", null, false, false, false },
        { "Movie.pt-BR.srt", "Movie", "subrip", "por-br", null, false, false, false },
        { "movie.EN.SRT", "Movie", "subrip", "eng", null, false, false, false },
        { "Movie.hi.srt", "Movie", "subrip", "hin", null, false, false, false },
        { "Movie.en.default.ass", "Movie", "ass", "eng", null, false, false, true },
        { "Movie.en.commentary.ssa", "Movie", "ssa", "eng", "commentary", false, false, false },
        { "Movie.vtt", "Movie", "webvtt", null, null, false, false, false },
        { "Movie.de.idx", "Movie", "dvd_subtitle", "ger", null, false, false, false },
        { "Movie.en.sub", "Movie", "microdvd", "eng", null, false, false, false },
        { "Movie.fr.sup", "Movie", "hdmv_pgs_subtitle", "fre", null, false, false, false },
        { "Movie_hr_forced.srt", "Movie", "subrip", "hrv", null, true, false, false },
        { "Movie (2019).hr.srt", "Movie (2019)", "subrip", "hrv", null, false, false, false },
        { "Show - S01E02.en.srt", "Show - S01E02", "subrip", "eng", null, false, false, false },
    };

    /// <summary>Verifies the language, flags, title and codec read from a table of file names.</summary>
    /// <param name="fileName">The subtitle file name.</param>
    /// <param name="video">The video's name without extension.</param>
    /// <param name="codec">The expected codec.</param>
    /// <param name="language">The expected language code.</param>
    /// <param name="title">The expected title.</param>
    /// <param name="forced">The expected forced flag.</param>
    /// <param name="hearingImpaired">The expected SDH flag.</param>
    /// <param name="isDefault">The expected default flag.</param>
    [Theory]
    [MemberData(nameof(Names))]
    public void TryParse_SubtitleOfTheVideo_ReadsTheName(string fileName, string video, string codec, string? language, string? title, bool forced, bool hearingImpaired, bool isDefault)
    {
        // Act
        var parsed = SidecarSubtitleName.TryParse(fileName, video, out var subtitle);

        // Assert
        parsed.Should().BeTrue();
        subtitle.Should().Be(new SidecarSubtitle(codec, language, title, forced, hearingImpaired, isDefault));
    }

    /// <summary>Verifies that files of another video, with another extension, or with a glued name are not taken.</summary>
    /// <param name="fileName">The file name.</param>
    [Theory]
    [InlineData("Other.hr.srt")]
    [InlineData("Movies.hr.srt")]
    [InlineData("Movie.hr.txt")]
    [InlineData("Movie.nfo")]
    [InlineData("Movie")]
    public void TryParse_NotASubtitleOfTheVideo_IsRefused(string fileName)
    {
        // Act
        var parsed = SidecarSubtitleName.TryParse(fileName, "Movie", out _);

        // Assert
        parsed.Should().BeFalse();
    }

    /// <summary>Verifies that a name starting with a language word is read as a lone file (OREQ-05), and one without is refused.</summary>
    /// <param name="fileName">The file name.</param>
    /// <param name="expected">The language code, or <c>null</c> when the name is refused.</param>
    [Theory]
    [InlineData("en.srt", "eng")]
    [InlineData("fr.forced.srt", "fre")]
    [InlineData("subs.srt", null)]
    [InlineData("en.txt", null)]
    public void TryParseLoneFile_Name_ReadsOnlyLanguageFirstNames(string fileName, string? expected)
    {
        // Act
        var parsed = SidecarSubtitleName.TryParseLoneFile(fileName, out var subtitle);

        // Assert
        parsed.Should().Be(expected is not null);
        if (expected is not null)
        {
            subtitle.Language.Should().Be(expected);
        }
    }

    /// <summary>Verifies the language words: codes of both lengths, names, regions, and rubbish.</summary>
    /// <param name="word">The word.</param>
    /// <param name="expected">The code, or <c>null</c>.</param>
    [Theory]
    [InlineData("hr", "hrv")]
    [InlineData("HRV", "hrv")]
    [InlineData("hrvatski", "hrv")]
    [InlineData("de", "ger")]
    [InlineData("deu", "ger")]
    [InlineData("zh-Hans", "chi-hans")]
    [InlineData("xx", null)]
    [InlineData("pt-", null)]
    [InlineData("", null)]
    public void Normalize_Word_GivesTheIso6392Code(string word, string? expected) =>
        LanguageCodes.Normalize(word).Should().Be(expected);

    /// <summary>Verifies that external indexes continue after the highest embedded index, also with gaps, and start at 0 without a file.</summary>
    [Fact]
    public void Assign_AfterEmbeddedStreams_ContinuesAfterTheHighestIndex()
    {
        // Act
        var withStreams = SubtitleTrackIndex.Assign([0, 1, 5], ["a.srt", "b.srt"]);
        var withoutStreams = SubtitleTrackIndex.Assign([], ["a.srt"]);

        // Assert
        withStreams.Should().Equal(6, 7);
        withoutStreams.Should().Equal(0);
    }
}
