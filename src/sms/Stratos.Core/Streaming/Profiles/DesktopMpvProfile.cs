// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Playback;

namespace Stratos.Core.Streaming.Profiles;

/// <summary>SMP and SSM on Windows, macOS and Linux, playing through libmpv (FFmpeg decoders).</summary>
/// <remarks>
/// <para>
/// <b>Every value is from research; verify on the device (SPK-01).</b> libmpv decodes with FFmpeg, so it plays nearly
/// every container and codec in software; the limits are the computer's speed and display, not the player. Dolby
/// Vision is reshaped by libplacebo (mpv's <c>gpu-next</c> output); assumed to work.
/// </para>
/// <para>Each line says what it rests on; a line marked "assumed" has no source and is the most likely to be wrong.</para>
/// </remarks>
public static class DesktopMpvProfile
{
    /// <summary>The profile's name.</summary>
    public const string Name = "desktop-mpv";

    private static readonly string[] _videoCodecs = ["h264", "hevc", "av1", "vp8", "vp9", "mpeg2video", "mpeg4", "vc1", "msmpeg4v3", "wmv3"];

    private static readonly string[] _audioCodecs =
        ["aac", "mp3", "mp2", "ac3", "eac3", "dts", "truehd", "flac", "alac", "opus", "vorbis", "pcm_s16le", "pcm_s24le", "wmav2"];

    /// <summary>Gets the profile.</summary>
    public static DeviceProfileDto Profile { get; } = new()
    {
        Name = Name,
        DirectPlay =
        [
            // FFmpeg demuxers and decoders: every common container with every common codec.
            new(["mkv", "webm", "mp4", "mov", "ts", "avi", "asf", "mpeg", "flv", "ogg"], _videoCodecs, _audioCodecs),
            new(["mp3", "flac", "ogg", "aac", "wav", "mp4", "asf", "opus", "ape", "wv"], [], [.. _audioCodecs, "ape", "wavpack"]),
        ],
        TranscodeVideoCodecs = ["h264", "hevc", "av1"],
        TranscodeAudioCodecs = ["aac", "ac3", "eac3", "flac", "opus", "mp3"],

        // No codec limits: software decoding (assumed fast enough for 4K HEVC on the computers SMP targets).
        HdrFormats = [HdrFormat.Hdr10, HdrFormat.Hdr10Plus, HdrFormat.Hlg, HdrFormat.DolbyVision],

        // mpv renders text (SubRip, ASS/SSA, WebVTT, mov_text) and image (PGS, DVD, DVB) subtitles itself.
        SubtitleFormats = ["subrip", "ass", "ssa", "webvtt", "mov_text", "hdmv_pgs_subtitle", "dvd_subtitle", "dvb_subtitle"],

        // Assumed: 7.1 through the operating system's mixer.
        MaxAudioChannels = 8,
    };
}
