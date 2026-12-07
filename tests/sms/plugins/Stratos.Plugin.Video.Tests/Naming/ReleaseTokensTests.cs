// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Video.Naming;

namespace Stratos.Plugin.Video.Tests.Naming;

/// <summary>Tests for <see cref="ReleaseNameTokens"/> (LNS-01.1): tokens read from release names.</summary>
public sealed class ReleaseTokensTests
{
    /// <summary>A release name gives the tokens it names: resolution, source, codec, audio, HDR, edition and group.</summary>
    /// <param name="name">The release name without its extension.</param>
    /// <param name="resolution">The expected vertical resolution, or <c>null</c>.</param>
    /// <param name="source">The expected source, or <c>null</c>.</param>
    /// <param name="codec">The expected video codec, or <c>null</c>.</param>
    /// <param name="audio">The expected first audio codec, or <c>null</c>.</param>
    /// <param name="hdr">The expected HDR format, or <c>null</c>.</param>
    /// <param name="group">The expected release group, or <c>null</c>.</param>
    [Theory]
    [InlineData("Dune.Part.Two.2024.2160p.UHD.BluRay.x265.10bit.HDR.DTS-HD.MA.5.1-GROUP", 2160, "BluRay", "H.265", "DTS-HD", "HDR", "GROUP")]
    [InlineData("The.Matrix.1999.1080p.BluRay.x264-SPARKS", 1080, "BluRay", "H.264", null, null, "SPARKS")]
    [InlineData("Movie.2019.720p.WEB-DL.H264.AAC-RARBG", 720, "WEB-DL", "H.264", "AAC", null, "RARBG")]
    [InlineData("Movie.2019.1080p.WEBRip.x265.DDP5.1.DV-FLUX", 1080, "WEBRip", "H.265", "E-AC-3", "Dolby Vision", "FLUX")]
    [InlineData("Show.S01E01.1080p.HDTV.x264-LOL", 1080, "HDTV", "H.264", null, null, "LOL")]
    [InlineData("Old.Film.1984.576p.DVDRip.XviD-CiNEFiLE", 576, "DVD", "XviD", null, null, "CiNEFiLE")]
    [InlineData("Film.2001.480p.DVD.MPEG2", 480, "DVD", null, null, null, null)]
    [InlineData("Film.2001.1080p.BluRay.REMUX.AVC.TrueHD.7.1-FGT", 1080, "BluRay", "H.264", "TrueHD", null, "FGT")]
    [InlineData("Movie.2015.2160p.WEB-DL.HEVC.HDR10.DDP.5.1-NTb", 2160, "WEB-DL", "H.265", "E-AC-3", "HDR10", "NTb")]
    [InlineData("Movie.2010.1080p.BluRay.AV1.FLAC.2.0-XYZ", 1080, "BluRay", "AV1", "FLAC", null, "XYZ")]
    [InlineData("Movie.2008.1080p.BluRay.DTS.x264.Directors.Cut-KRaLiMaRKo", 1080, "BluRay", "H.264", "DTS", null, "KRaLiMaRKo")]
    [InlineData("Movie.2008.Extended.Cut.720p.BDRip.x264.AC3-GRP", 720, "BluRay", "H.264", "AC-3", null, "GRP")]
    [InlineData("Movie.2012.1080p.BluRay.x264.HLG.AAC-GRP", 1080, "BluRay", "H.264", "AAC", "HLG", "GRP")]
    [InlineData("Movie.2020.IMAX.2160p.WEB.H265.OPUS-TAG", 2160, "WEB", "H.265", "Opus", null, "TAG")]
    [InlineData("Movie.Name.1920x1080.DVB.MPEG2", 1080, null, null, null, null, null)]
    [InlineData("Spider-Man.2002.1080p.BluRay.x264-SPARKS", 1080, "BluRay", "H.264", null, null, "SPARKS")]
    [InlineData("Spider-Man", null, null, null, null, null, null)]
    [InlineData("Mission-Impossible.1996", null, null, null, null, null, null)]
    [InlineData("Ghost.in.the.Shell.1995.Remastered.1080p.BluRay", 1080, "BluRay", null, null, null, null)]
    [InlineData("Movie.2003.4K.UHD.HDR.TrueHD.x265-GRP", 2160, null, "H.265", "TrueHD", "HDR", "GRP")]
    [InlineData("Movie.2003.1080i.HDTV.DTS-GRP", 1080, "HDTV", null, "DTS", null, "GRP")]
    [InlineData("Movie.2003.720p.DTS-HD.MA.x264-GRP", 720, null, "H.264", "DTS-HD", null, "GRP")]
    [InlineData("Movie.2003.720p.AAC-GRP", 720, null, null, "AAC", null, "GRP")]
    [InlineData("Movie.Unrated.2001.1080p.BluRay.x264.Dolby.Vision-GRP", 1080, "BluRay", "H.264", null, "Dolby Vision", "GRP")]
    [InlineData("Plain Title Without Tokens", null, null, null, null, null, null)]
    [InlineData("", null, null, null, null, null, null)]
    [InlineData("Movie 2000 1080p x264 THEATRICAL", 1080, null, "H.264", null, null, null)]
    [InlineData("My_Film_2018_720p_WEBRip_x264-Trix", 720, "WEBRip", "H.264", null, null, "Trix")]
    [InlineData("A.Film.2011.1080p.BluRay.x264.VP9.TrueHD-GRP", 1080, "BluRay", "H.264", "TrueHD", null, "GRP")]
    [InlineData("Film.2011.1080p.XviD.MP3-GRP", 1080, null, "XviD", null, null, "GRP")]
    [InlineData("Film.2011.1080p.VP9.OPUS-GRP", 1080, null, "VP9", "Opus", null, "GRP")]
    [InlineData("Film.2011.1080p.WEB.DD+.5.1.H.264-GRP", 1080, "WEB", "H.264", "E-AC-3", null, "GRP")]
    [InlineData("Film.2011.1080p.BluRay.DD.5.1.x264-GRP", 1080, "BluRay", "H.264", "AC-3", null, "GRP")]
    [InlineData("Film.2011.1080p.BluRay.REMASTERED.x264-GRP", 1080, "BluRay", "H.264", null, null, "GRP")]
    [InlineData("Film.2011.1080p.BluRay.Dual.Audio.AAC.x264-GRP", 1080, "BluRay", "H.264", "AAC", null, "GRP")]
    [InlineData("Film.2011.1080p.BluRay.x264.HDR.AC3-GRP", 1080, "BluRay", "H.264", "AC-3", "HDR", "GRP")]
    [InlineData("Film.2011.1080p.BluRay.x264.DTS-ES-GRP", 1080, "BluRay", "H.264", "DTS", null, "GRP")]
    [InlineData("Film.2011.1080p.BluRay.x264.Directors.Cut-GRP", 1080, "BluRay", "H.264", null, null, "GRP")]
    [InlineData("Film.2011.1080p.BluRay.x264.IMAX-GRP", 1080, "BluRay", "H.264", null, null, "GRP")]
    [InlineData("Film.2011.1080p.BluRay.x264.Extended-GRP", 1080, "BluRay", "H.264", null, null, "GRP")]
    [InlineData("Film.2011.1080p.BluRay.x264.Unrated-GRP", 1080, "BluRay", "H.264", null, null, "GRP")]
    [InlineData("Film.2011.1080p.BluRay.x264.Theatrical-GRP", 1080, "BluRay", "H.264", null, null, "GRP")]
    [InlineData("Film.2011.1080P.BLURAY.X264.AAC-GRP", 1080, "BluRay", "H.264", "AAC", null, "GRP")]
    [InlineData("Film.2011.1080p.BluRay.X265.AAC-GRP", 1080, "BluRay", "H.265", "AAC", null, "GRP")]
    [InlineData("Film.2011.1080p.BluRay.HEVC.AAC-GRP", 1080, "BluRay", "H.265", "AAC", null, "GRP")]
    [InlineData("Film.2011.1080p.BluRay.AVC.AAC-GRP", 1080, "BluRay", "H.264", "AAC", null, "GRP")]
    [InlineData("Film.2011.1080p.BluRay.x264.TrueHD.Atmos-GRP", 1080, "BluRay", "H.264", "TrueHD", null, "GRP")]
    [InlineData("Film.2011.720p.WEB-DL.x264.AAC-GRP", 720, "WEB-DL", "H.264", "AAC", null, "GRP")]
    [InlineData("Film.2011.720p.WEBDL.x264.AAC-GRP", 720, "WEB-DL", "H.264", "AAC", null, "GRP")]
    [InlineData("Film.2011.720p.WEB.DL.x264.AAC-GRP", 720, "WEB-DL", "H.264", "AAC", null, "GRP")]
    [InlineData("Film.2011.720p.WEB-RIP.x264.AAC-GRP", 720, "WEBRip", "H.264", "AAC", null, "GRP")]
    [InlineData("Film.2011.720p.BluRay.x264.AAC-GRP", 720, "BluRay", "H.264", "AAC", null, "GRP")]
    [InlineData("Film.2011.720p.BDRip.x264.AAC-GRP", 720, "BluRay", "H.264", "AAC", null, "GRP")]
    [InlineData("Film.2011.720p.BRRip.x264.AAC-GRP", 720, "BluRay", "H.264", "AAC", null, "GRP")]
    [InlineData("Film.2011.720p.HDRip.x264.AAC-GRP", 720, null, "H.264", "AAC", null, "GRP")]
    public void Parse_ReleaseName_ReadsItsTokens(
        string name,
        int? resolution,
        string? source,
        string? codec,
        string? audio,
        string? hdr,
        string? group)
    {
        var tokens = ReleaseNameTokens.Parse(name);

        tokens.Resolution.Should().Be(resolution);
        tokens.Source.Should().Be(source);
        tokens.Codec.Should().Be(codec);
        tokens.Audio.Should().Be(audio);
        tokens.Hdr.Should().Be(hdr);
        tokens.ReleaseGroup.Should().Be(group);
    }

    /// <summary>A remux is flagged, even when the source is also named.</summary>
    /// <param name="name">A remux release name.</param>
    [Theory]
    [InlineData("Film.2001.1080p.BluRay.REMUX.AVC.TrueHD.7.1-FGT")]
    [InlineData("Film.2001.2160p.UHD.BluRay.Remux.HEVC-GRP")]
    public void Parse_Remux_IsFlagged(string name)
    {
        ReleaseNameTokens.Parse(name).IsRemux.Should().BeTrue();
    }

    /// <summary>A name without a remux token is not flagged.</summary>
    /// <param name="name">A non-remux release name.</param>
    [Theory]
    [InlineData("Film.2001.1080p.BluRay.x264-GRP")]
    public void Parse_NoRemuxToken_IsNotFlagged(string name)
    {
        ReleaseNameTokens.Parse(name).IsRemux.Should().BeFalse();
    }

    /// <summary>Dimensions in another form (1920x800) give the height as the resolution.</summary>
    [Fact]
    public void Parse_Dimensions_GiveTheHeight()
    {
        ReleaseNameTokens.Parse("Film.1920x800.DVDRip").Resolution.Should().Be(800);
    }

    /// <summary>Null is refused rather than read as an empty name.</summary>
    [Fact]
    public void Parse_Null_Throws()
    {
        var act = () => ReleaseNameTokens.Parse(null!);

        act.Should().Throw<ArgumentNullException>();
    }
}
