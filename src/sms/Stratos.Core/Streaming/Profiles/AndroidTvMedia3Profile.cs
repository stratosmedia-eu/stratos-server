// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Playback;

namespace Stratos.Core.Streaming.Profiles;

/// <summary>Android TV and Google TV devices (and Fire TV) playing through Media3 / ExoPlayer in SMP.</summary>
/// <remarks>
/// <para>
/// <b>Every value is from research; verify on the device (SPK-01).</b> Source read: the Media3 "Supported formats"
/// page (containers it extracts: MP4, Matroska/WebM, MPEG-TS, Ogg, FLAC, MP3; decoding uses the device's
/// MediaCodec decoders, so video and multichannel audio depend on the device). The values are those of a 2020+ Google
/// TV device (Chromecast with Google TV class): H.264, HEVC, VP9 decoders, AV1 only on newer chips.
/// </para>
/// <para>Each line says what it rests on; a line marked "assumed" has no source and is the most likely to be wrong.</para>
/// </remarks>
public static class AndroidTvMedia3Profile
{
    /// <summary>The profile's name.</summary>
    public const string Name = "android-tv-media3";

    /// <summary>Gets the profile.</summary>
    public static DeviceProfileDto Profile { get; } = new()
    {
        Name = Name,
        DirectPlay =
        [
            // Media3 extractors: MP4, Matroska/WebM, MPEG-TS. Video: device decoders, assumed H.264, HEVC, VP9 (AV1 left out: newer chips only).
            // Audio: AAC, MP3, Opus, Vorbis, FLAC decode on every Android TV (platform decoders); AC-3/E-AC-3 decoded or passed through on most TV devices (assumed).
            new(["mp4", "mov"], ["h264", "hevc", "vp9"], ["aac", "mp3", "ac3", "eac3", "flac", "opus"]),
            new(["mkv", "webm"], ["h264", "hevc", "vp8", "vp9"], ["aac", "mp3", "ac3", "eac3", "flac", "opus", "vorbis"]),
            new(["ts"], ["h264", "hevc", "mpeg2video"], ["aac", "mp3", "ac3", "eac3"]),

            // Audio-only files: Media3 extracts MP3, FLAC, Ogg, MP4/M4A, AAC (ADTS), WAV.
            new(["mp3", "flac", "ogg", "aac", "wav"], [], ["mp3", "flac", "vorbis", "opus", "aac", "pcm_s16le"]),
        ],

        // Media3 plays HLS with fMP4 segments (Supported formats: HLS, fMP4 and TS).
        TranscodeVideoCodecs = ["h264", "hevc"],
        TranscodeAudioCodecs = ["aac", "ac3", "eac3", "mp3", "opus", "flac"],
        CodecLimits =
        [
            // Assumed from typical 4K Google TV hardware decoders: H.264 High up to level 5.1, HEVC Main 10 up to 5.1, VP9 profile 2.
            new("h264", MaxWidth: 3840, MaxHeight: 2160, MaxBitDepth: 8, MaxLevel: 51, MaxFrameRate: 60),
            new("hevc", MaxWidth: 3840, MaxHeight: 2160, MaxBitDepth: 10, MaxLevel: 153, MaxFrameRate: 60, Profiles: ["Main", "Main 10"]),
            new("vp9", MaxWidth: 3840, MaxHeight: 2160, MaxBitDepth: 10, MaxFrameRate: 60),
            new("mpeg2video", MaxWidth: 1920, MaxHeight: 1080),
        ],

        // Assumed: HDR10 and HLG on HDR-capable devices; Dolby Vision and HDR10+ only on some (left out).
        HdrFormats = [HdrFormat.Hdr10, HdrFormat.Hlg],

        // Media3 text renderers: SubRip, WebVTT, SSA/ASS (basic styling), TTML; PGS (image) is supported too (Media3 PgsDecoder).
        SubtitleFormats = ["subrip", "webvtt", "ass", "ssa", "hdmv_pgs_subtitle", "dvb_subtitle"],
        MaxWidth = 3840,
        MaxHeight = 2160,

        // Assumed: like the Samsung profile; the client caps a remote session.
        MaxBitrate = 120_000_000,

        // Assumed: 5.1; 7.1 PCM works on some devices only.
        MaxAudioChannels = 6,
    };
}
