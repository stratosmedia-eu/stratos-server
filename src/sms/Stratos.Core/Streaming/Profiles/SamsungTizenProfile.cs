// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Playback;

namespace Stratos.Core.Streaming.Profiles;

/// <summary>
/// Samsung TVs with Tizen 5.5 or later (2020 models on) playing through AVPlay (<c>webapis.avplay</c>) in SMP-TV Web.
/// </summary>
/// <remarks>
/// <para>
/// <b>Values from Samsung's specifications and jellyfin-web, checked where SPK-02 measured them on the owner's Smart Monitor (Tizen 9.0, AVPlay 7.0): H.264, HEVC 8/10-bit and HDR10 in MP4 and MKV, HLS with TS and fMP4, VP9 and AC-3/E-AC-3 play; DTS and AV1 do not.</b>
/// The limits are the ceiling for the platform (4K models); a device narrows them with its deviceCapabilities (GAPS #71). Sources read: Samsung's published TV media
/// specifications (containers, codecs, 4K/60 limits, DTS dropped from 2018 models), and jellyfin-web's
/// <c>src/scripts/browserDeviceProfile.js</c> @ fb9fff4 (facts only, no code taken): no DTS on Tizen 4+, no Dolby Vision
/// on Tizen at all (the HDR10 fallback layer plays), FLAC inside video plays with a delay, Opus inside MP4 only from
/// Tizen 6, HLS in fMP4 works.
/// </para>
/// <para>Each line says what it rests on; a line marked "assumed" has no source and is the most likely to be wrong.</para>
/// </remarks>
public static class SamsungTizenProfile
{
    /// <summary>The profile's name.</summary>
    public const string Name = "samsung-tizen";

    /// <summary>Gets the profile.</summary>
    public static DeviceProfileDto Profile { get; } = new()
    {
        Name = Name,
        DirectPlay =
        [
            // Samsung specs: MP4 with H.264, HEVC, MPEG-4 Part 2, AV1 (2020+); AAC, MP3, AC-3, E-AC-3. Opus in MP4: Tizen 6+ only (jellyfin-web), left out.
            new(["mp4", "mov"], ["h264", "hevc", "mpeg4"], ["aac", "mp3", "ac3", "eac3"]),

            // Samsung specs: MKV with those codecs plus VP8/VP9; audio adds Vorbis, Opus (jellyfin-web: Opus in MKV on Tizen 3+). FLAC left out (delay, jellyfin-web).
            new(["mkv", "webm"], ["h264", "hevc", "mpeg4", "vp8", "vp9"], ["aac", "mp3", "ac3", "eac3", "vorbis", "opus"]),

            // Samsung specs: MPEG-TS with H.264, HEVC, MPEG-2.
            new(["ts"], ["h264", "hevc", "mpeg2video"], ["aac", "mp3", "ac3", "eac3"]),

            // Audio-only files (music): Samsung specs list MP3, AAC/M4A, FLAC, OGG for the audio player; assumed the same in AVPlay.
            new(["mp3", "aac", "flac", "ogg"], [], ["mp3", "aac", "flac", "vorbis", "opus"]),
        ],

        // jellyfin-web: HEVC in HLS fMP4 on Tizen; H.264 everywhere. The server encodes H.264 only for now.
        TranscodeVideoCodecs = ["h264", "hevc"],

        // AAC always; AC-3 and E-AC-3 copied from the file (Samsung specs). DTS and TrueHD are not played (no DTS since 2018 models).
        TranscodeAudioCodecs = ["aac", "ac3", "eac3", "mp3"],
        CodecLimits =
        [
            // Samsung specs: H.264 up to 4K at 60 fps, High profile, level 5.1; 8 bit. jellyfin-web allows level 5.2 only in the packaged app.
            new("h264", MaxWidth: 3840, MaxHeight: 2160, MaxBitDepth: 8, MaxLevel: 51, MaxFrameRate: 60),

            // Samsung specs: HEVC Main and Main 10 up to 4K at 60 fps; level 5.1 (FFmpeg reports level × 30, so 153).
            new("hevc", MaxWidth: 3840, MaxHeight: 2160, MaxBitDepth: 10, MaxLevel: 153, MaxFrameRate: 60, Profiles: ["Main", "Main 10"]),

            // Samsung specs: VP9 up to 4K at 60 fps, 10 bit (VP9 plays on the reference device, SPK-02). AV1 left out: it fails
            // on the reference device (PLAYER_ERROR_INVALID_OPERATION, SPK-02) although Samsung lists it for 2020+ models.
            new("vp9", MaxWidth: 3840, MaxHeight: 2160, MaxBitDepth: 10, MaxFrameRate: 60),

            // Samsung specs: MPEG-2 and MPEG-4 Part 2 up to 1080p.
            new("mpeg2video", MaxWidth: 1920, MaxHeight: 1080),
            new("mpeg4", MaxWidth: 1920, MaxHeight: 1080),
        ],

        // Samsung: HDR10, HDR10+ and HLG on HDR models; jellyfin-web: no Dolby Vision on Tizen.
        HdrFormats = [HdrFormat.Hdr10, HdrFormat.Hdr10Plus, HdrFormat.Hlg],

        // AVPlay renders SRT and WebVTT text itself (Samsung AVPlay guide); assumed none of the image formats.
        SubtitleFormats = ["subrip", "webvtt"],
        MaxWidth = 3840,
        MaxHeight = 2160,

        // Assumed: a safe ceiling for local 4K remuxes over Wi-Fi; the bandwidth cap of a session comes from the client.
        MaxBitrate = 120_000_000,

        // Assumed: 5.1 over the TV's own output or ARC.
        MaxAudioChannels = 6,
    };
}
