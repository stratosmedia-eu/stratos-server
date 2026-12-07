// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text;
using Stratos.Core.Subtitles;

namespace Stratos.Core.Tests.Subtitles;

/// <summary>Tests for <see cref="SubtitleText"/>: character set detection and SubRip → WebVTT (SUB-02).</summary>
public sealed class SubtitleTextTests
{
    private const string Croatian = "Dobro jutro, čovječe! Šuma žubori, đak ćuti. ČŠŽĐĆ";

    private static Encoding Windows(int codePage)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(codePage);
    }

    /// <summary>Verifies that a Croatian file in Windows-1250 is read correctly with the language, and also without it (the š/ž bytes give it away).</summary>
    /// <param name="language">The language hint, or <c>null</c>.</param>
    [Theory]
    [InlineData("hrv")]
    [InlineData("hrv-hr")]
    [InlineData(null)]
    public void Decode_Windows1250Croatian_KeepsTheLetters(string? language)
    {
        // Arrange
        var bytes = Windows(1250).GetBytes(Croatian);

        // Act
        var text = SubtitleText.Decode(bytes, language);

        // Assert
        text.Should().Be(Croatian);
    }

    /// <summary>Verifies the Unicode forms: UTF-8 with and without a mark, UTF-16 with a mark and without.</summary>
    [Fact]
    public void Decode_UnicodeForms_AreAllRead()
    {
        // Arrange
        var utf8 = new UTF8Encoding(false).GetBytes(Croatian);
        byte[] utf8Marked = [0xEF, 0xBB, 0xBF, .. utf8];
        byte[] utf16Marked = [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(Croatian)];
        byte[] utf16BigMarked = [0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(Croatian)];
        var utf16Bare = Encoding.Unicode.GetBytes("1\n00:00:01,000 --> 00:00:02,000\n" + Croatian);

        // Act and Assert
        SubtitleText.Decode(utf8, "hrv").Should().Be(Croatian);
        SubtitleText.Decode(utf8Marked).Should().Be(Croatian);
        SubtitleText.Decode(utf16Marked).Should().Be(Croatian);
        SubtitleText.Decode(utf16BigMarked).Should().Be(Croatian);
        SubtitleText.Decode(utf16Bare).Should().Contain(Croatian);
    }

    /// <summary>Verifies that Western, Cyrillic and Greek files follow the language, and an unknown language with accents but no š/ž is Western.</summary>
    [Fact]
    public void Decode_LegacyFiles_FollowTheLanguage()
    {
        // Act and Assert
        SubtitleText.Decode(Windows(1252).GetBytes("Café déjà vu, über, señor"), null).Should().Be("Café déjà vu, über, señor");
        SubtitleText.Decode(Windows(1251).GetBytes("Привет, мир"), "rus").Should().Be("Привет, мир");
        SubtitleText.Decode(Windows(1253).GetBytes("Καλημέρα"), "gre").Should().Be("Καλημέρα");
    }

    /// <summary>Verifies that a SubRip file becomes WebVTT: header, dotted timestamps, no cue numbers, cue text kept line by line.</summary>
    [Fact]
    public void SubRipToWebVtt_TwoCues_ConvertsHeaderTimestampsAndText()
    {
        // Arrange
        var srt = "﻿1\r\n00:00:01,500 --> 00:00:03,250\r\nDobro jutro,\r\nčovječe!\r\n\r\n2\r\n01:02:03,4 --> 01:02:05,000 X1:100\r\nŠuma\r\n";

        // Act
        var vtt = SubtitleText.SubRipToWebVtt(srt);

        // Assert
        vtt.Should().Be("WEBVTT\n\n00:00:01.500 --> 00:00:03.250\nDobro jutro,\nčovječe!\n\n01:02:03.400 --> 01:02:05.000\nŠuma\n");
    }

    /// <summary>Verifies the text rules: font and ASS override tags go, i/b/u stay, and <c>&lt;</c> and <c>&amp;</c> are escaped.</summary>
    [Fact]
    public void SubRipToWebVtt_MarkupInText_IsMadeSafe()
    {
        // Arrange
        var srt = "1\n00:00:01,000 --> 00:00:02,000\n<i>Tom &amp; Jerry</i> <font color=\"#fff\">I <3 you</font> {\\an8}A & B\n";

        // Act
        var vtt = SubtitleText.SubRipToWebVtt(srt);

        // Assert
        vtt.Should().Contain("<i>Tom &amp; Jerry</i> I &lt;3 you A &amp; B\n");
        vtt.Should().NotContain("font").And.NotContain("an8");
    }

    /// <summary>Verifies that a cue that lost its blank line, an empty cue, and a file without cues are handled.</summary>
    [Fact]
    public void SubRipToWebVtt_RaggedFiles_AreHandled()
    {
        // Arrange
        var glued = "1\n00:00:01,000 --> 00:00:02,000\nA\n2\n00:00:03,000 --> 00:00:04,000\nB\n";
        var empty = "1\n00:00:01,000 --> 00:00:02,000\n\n\n";

        // Act and Assert
        SubtitleText.SubRipToWebVtt(glued).Should().Contain("00:00:03.000 --> 00:00:04.000\nB\n");
        SubtitleText.SubRipToWebVtt(empty).Should().Be("WEBVTT\n");
        SubtitleText.SubRipToWebVtt("nothing here").Should().Be("WEBVTT\n");
    }

    /// <summary>Verifies which codecs are pictures, ASS, or SubRip.</summary>
    [Fact]
    public void Codecs_ByName_AreClassified()
    {
        // Assert
        SubtitleCodecs.IsImage("hdmv_pgs_subtitle").Should().BeTrue();
        SubtitleCodecs.IsImage("dvd_subtitle").Should().BeTrue();
        SubtitleCodecs.IsImage("subrip").Should().BeFalse();
        SubtitleCodecs.IsAss("SSA").Should().BeTrue();
        SubtitleCodecs.IsSubRip("srt").Should().BeTrue();
        SubtitleFormats.TryParse(".VTT", out var format).Should().BeTrue();
        format.Should().Be(SubtitleFormat.WebVtt);
    }

    /// <summary>
    /// Verifies that no language, known or unknown, makes <see cref="SubtitleText.Decode"/> throw for a file that is not UTF-8: the legacy
    /// code page comes from our own table, never from a charset name, and a language without a table entry reads as Western (Jellyfin 12.3, PR #18309).
    /// </summary>
    /// <param name="language">An ISO 639-2 code, a code with a region, an unknown code, or rubbish.</param>
    [Theory]
    [InlineData("hrv")]
    [InlineData("rus")]
    [InlineData("jpn")]
    [InlineData("hr-HR")]
    [InlineData("xyz")]
    [InlineData("not-a-charset-\u00e9")]
    [InlineData("")]
    public void Decode_LegacyBytesAnyLanguage_NeverThrows(string language)
    {
        // Arrange
        byte[] data = [0x48, 0x69, 0x20, 0xE9, 0x9A, 0xFF];

        // Act
        var text = SubtitleText.Decode(data, language);

        // Assert
        text.Should().StartWith("Hi ");
    }
}
