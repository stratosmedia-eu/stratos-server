// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Plugin.Video.Naming;
using Stratos.Sdk.Playback;

namespace Stratos.Plugin.Video.Tests.Naming;

/// <summary>Tests merging release-name tags with the streams the scan probe stored (LNS-01.2).</summary>
public sealed class ReleaseTokensProbeMergeTests
{
    /// <summary>Verifies known probe values replace conflicting name tags while non-probed facts remain from the name.</summary>
    [Fact]
    public void MergeWithProbe_ConflictingVideoAndAudioTokens_UsesProbeAndKeepsNameOnlyFacts()
    {
        var tokens = ReleaseNameTokens.Parse("Movie.1080p.x265.DolbyVision.AAC.BluRay.REMUX.Extended-GROUP");
        var streams = new[]
        {
            Stream(0, MediaStreamKind.Video, "h264", height: 720, hdr: HdrFormat.Hdr10Plus),
            Stream(1, MediaStreamKind.Audio, "eac3"),
        };

        var merged = ReleaseNameTokens.MergeWithProbe(tokens, streams);

        merged.Resolution.Should().Be(720);
        merged.Codec.Should().Be("H.264");
        merged.Audio.Should().Be("E-AC-3");
        merged.Hdr.Should().Be("HDR10+");
        merged.Source.Should().Be("BluRay");
        merged.IsRemux.Should().BeTrue();
        merged.Edition.Should().Be("Extended");
        merged.ReleaseGroup.Should().Be("GROUP");
    }

    /// <summary>Verifies the default video and audio stream win when a file contains more than one of each kind.</summary>
    [Fact]
    public void MergeWithProbe_DefaultStreamsExist_UsesDefaults()
    {
        var tokens = ReleaseNameTokens.Parse("Movie.2160p.x265.DTS.HDR10");
        var streams = new[]
        {
            Stream(0, MediaStreamKind.Video, "h264", height: 1080),
            Stream(1, MediaStreamKind.Video, "hevc", height: 2160, isDefault: true, hdr: HdrFormat.Hdr10),
            Stream(2, MediaStreamKind.Audio, "aac"),
            Stream(3, MediaStreamKind.Audio, "truehd", isDefault: true),
        };

        var merged = ReleaseNameTokens.MergeWithProbe(tokens, streams);

        merged.Resolution.Should().Be(2160);
        merged.Codec.Should().Be("H.265");
        merged.Audio.Should().Be("TrueHD");
        merged.Hdr.Should().Be("HDR10");
    }

    /// <summary>Verifies probe codecs outside the release parser's short list still replace conflicting name tokens.</summary>
    [Fact]
    public void MergeWithProbe_ProbeCodecsOutsideNameVocabulary_UsesProbeValues()
    {
        var tokens = ReleaseNameTokens.Parse("Movie.x265.DTS");
        var streams = new[]
        {
            Stream(0, MediaStreamKind.Video, "mpeg4"),
            Stream(1, MediaStreamKind.Audio, "mp3"),
        };

        var merged = ReleaseNameTokens.MergeWithProbe(tokens, streams);

        merged.Codec.Should().Be("MPEG-4");
        merged.Audio.Should().Be("MP3");
    }

    /// <summary>Verifies absent probe fields keep their release-name values and probed SDR clears a claimed HDR format.</summary>
    [Fact]
    public void MergeWithProbe_MissingStreamsOrSdr_UsesNameFallbackAndClearsHdr()
    {
        var tokens = ReleaseNameTokens.Parse("Movie.1080p.x265.DTS.HDR10");
        var noProbe = ReleaseNameTokens.MergeWithProbe(tokens, null);
        var sdr = ReleaseNameTokens.MergeWithProbe(tokens, [Stream(0, MediaStreamKind.Video, "hevc", height: 1080, hdr: HdrFormat.Sdr)]);

        noProbe.Should().Be(tokens);
        sdr.Codec.Should().Be("H.265");
        sdr.Audio.Should().Be("DTS");
        sdr.Hdr.Should().BeNull();
    }

    private static MediaStream Stream(int index, MediaStreamKind kind, string codec, int? height = null, bool isDefault = false, HdrFormat? hdr = null) =>
        MediaStream.Create(index, kind, codec, height: height, isDefault: isDefault, hdr: hdr).Value;
}
