// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record with Jellyfin's defaults, enums as their JSON names, no paths, 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Model/Configuration/EncodingOptions.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>
/// The answer to <c>/System/Configuration/encoding</c>: Jellyfin's transcoding settings, here always Jellyfin's defaults,
/// because Stratos' own settings live in SSM and nothing in a Jellyfin app changes them.
/// </summary>
/// <remarks>
/// Apps read it while playing: jellyfin-web looks at <see cref="EnableFallbackFont"/> before it renders ASS subtitles, and
/// Moonfin asks for it before playback. Every property is sent, since generated SDK models may treat a missing
/// non-nullable property as an error. The file system paths (transcoding folder, FFmpeg, fonts) are left out.
/// </remarks>
internal sealed record EncodingOptions
{
    /// <summary>Gets the number of FFmpeg threads; -1 is automatic.</summary>
    public int EncodingThreadCount { get; init; } = -1;

    /// <summary>Gets a value indicating whether a fallback font is used for subtitles.</summary>
    public bool EnableFallbackFont { get; init; }

    /// <summary>Gets a value indicating whether audio is encoded with a variable bitrate.</summary>
    public bool EnableAudioVbr { get; init; }

    /// <summary>Gets the boost applied when audio is mixed down.</summary>
    public double DownMixAudioBoost { get; init; } = 2;

    /// <summary>Gets the algorithm for mixing down to stereo.</summary>
    public string DownMixStereoAlgorithm { get; init; } = "None";

    /// <summary>Gets FFmpeg's muxing queue size.</summary>
    public int MaxMuxingQueueSize { get; init; } = 2048;

    /// <summary>Gets a value indicating whether transcoding is throttled.</summary>
    public bool EnableThrottling { get; init; }

    /// <summary>Gets the delay before throttling, in seconds.</summary>
    public int ThrottleDelaySeconds { get; init; } = 180;

    /// <summary>Gets a value indicating whether played segments are deleted.</summary>
    public bool EnableSegmentDeletion { get; init; }

    /// <summary>Gets how long segments are kept, in seconds.</summary>
    public int SegmentKeepSeconds { get; init; } = 720;

    /// <summary>Gets the kind of hardware acceleration; none.</summary>
    public string HardwareAccelerationType { get; init; } = "none";

    /// <summary>Gets the VA-API device.</summary>
    public string VaapiDevice { get; init; } = "/dev/dri/renderD128";

    /// <summary>Gets the Quick Sync device.</summary>
    public string QsvDevice { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether HDR is tone-mapped.</summary>
    public bool EnableTonemapping { get; init; }

    /// <summary>Gets a value indicating whether VPP tone mapping is used.</summary>
    public bool EnableVppTonemapping { get; init; }

    /// <summary>Gets a value indicating whether VideoToolbox tone mapping is used.</summary>
    public bool EnableVideoToolboxTonemapping { get; init; }

    /// <summary>Gets the tone-mapping algorithm.</summary>
    public string TonemappingAlgorithm { get; init; } = "bt2390";

    /// <summary>Gets the tone-mapping mode.</summary>
    public string TonemappingMode { get; init; } = "auto";

    /// <summary>Gets the tone-mapping range.</summary>
    public string TonemappingRange { get; init; } = "auto";

    /// <summary>Gets the tone-mapping desaturation.</summary>
    public double TonemappingDesat { get; init; }

    /// <summary>Gets the tone-mapping peak.</summary>
    public double TonemappingPeak { get; init; } = 100;

    /// <summary>Gets the tone-mapping parameter.</summary>
    public double TonemappingParam { get; init; }

    /// <summary>Gets the VPP tone-mapping brightness.</summary>
    public double VppTonemappingBrightness { get; init; } = 16;

    /// <summary>Gets the VPP tone-mapping contrast.</summary>
    public double VppTonemappingContrast { get; init; } = 1;

    /// <summary>Gets the H.264 constant rate factor.</summary>
    public int H264Crf { get; init; } = 23;

    /// <summary>Gets the H.265 constant rate factor.</summary>
    public int H265Crf { get; init; } = 28;

    /// <summary>Gets the encoder preset.</summary>
    public string EncoderPreset { get; init; } = "auto";

    /// <summary>Gets a value indicating whether deinterlacing doubles the frame rate.</summary>
    public bool DeinterlaceDoubleRate { get; init; }

    /// <summary>Gets the deinterlacing method.</summary>
    public string DeinterlaceMethod { get; init; } = "yadif";

    /// <summary>Gets a value indicating whether 10-bit HEVC is decoded in hardware.</summary>
    public bool EnableDecodingColorDepth10Hevc { get; init; } = true;

    /// <summary>Gets a value indicating whether 10-bit VP9 is decoded in hardware.</summary>
    public bool EnableDecodingColorDepth10Vp9 { get; init; } = true;

    /// <summary>Gets a value indicating whether 10-bit HEVC RExt is decoded in hardware.</summary>
    public bool EnableDecodingColorDepth10HevcRext { get; init; }

    /// <summary>Gets a value indicating whether 12-bit HEVC RExt is decoded in hardware.</summary>
    public bool EnableDecodingColorDepth12HevcRext { get; init; }

    /// <summary>Gets a value indicating whether the enhanced NVDEC decoder is used.</summary>
    public bool EnableEnhancedNvdecDecoder { get; init; } = true;

    /// <summary>Gets a value indicating whether the system's native hardware decoder is preferred.</summary>
    public bool PreferSystemNativeHwDecoder { get; init; } = true;

    /// <summary>Gets a value indicating whether Intel's low-power H.264 encoder is used.</summary>
    public bool EnableIntelLowPowerH264HwEncoder { get; init; }

    /// <summary>Gets a value indicating whether Intel's low-power HEVC encoder is used.</summary>
    public bool EnableIntelLowPowerHevcHwEncoder { get; init; }

    /// <summary>Gets a value indicating whether hardware encoding is used.</summary>
    public bool EnableHardwareEncoding { get; init; } = true;

    /// <summary>Gets a value indicating whether HEVC may be encoded.</summary>
    public bool AllowHevcEncoding { get; init; }

    /// <summary>Gets a value indicating whether AV1 may be encoded.</summary>
    public bool AllowAv1Encoding { get; init; }

    /// <summary>Gets a value indicating whether subtitles are extracted.</summary>
    public bool EnableSubtitleExtraction { get; init; } = true;

    /// <summary>Gets the subtitle extraction timeout in minutes.</summary>
    public int SubtitleExtractionTimeoutMinutes { get; init; } = 30;

    /// <summary>Gets the codecs decoded in hardware.</summary>
    public IReadOnlyList<string> HardwareDecodingCodecs { get; init; } = ["h264", "vc1"];

    /// <summary>Gets the extensions for which keyframes are extracted on demand from metadata.</summary>
    public IReadOnlyList<string> AllowOnDemandMetadataBasedKeyframeExtractionForExtensions { get; init; } = ["mkv"];

    /// <summary>Gets how audio is cut when an HLS stream seeks.</summary>
    public string HlsAudioSeekStrategy { get; init; } = "TrimCopiedAudio";
}
