// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Playback;

/// <summary>
/// What a device can play. The client sends it with a playback-info request, and the server decides
/// from it whether to play directly, remux, or transcode.
/// </summary>
/// <remarks>
/// Codec, container, and subtitle format names are lowercase FFmpeg names. The server ships
/// built-in profiles for the Stratos clients; a client may start from one and adjust it to the
/// actual device.
/// </remarks>
public sealed record DeviceProfileDto
{
    /// <summary>A name for logs and diagnostics, for example <c>samsung-tizen</c>.</summary>
    public required string Name { get; init; }

    /// <summary>The container and codec combinations the device plays directly.</summary>
    public required IReadOnlyList<DirectPlayProfileDto> DirectPlay { get; init; }

    /// <summary>The video codecs the device accepts from a transcode, most preferred first.</summary>
    public required IReadOnlyList<string> TranscodeVideoCodecs { get; init; }

    /// <summary>The audio codecs the device accepts from a remux or transcode, most preferred first.</summary>
    public required IReadOnlyList<string> TranscodeAudioCodecs { get; init; }

    /// <summary>Limits per video codec. A codec without an entry is limited only by the device-wide maximums.</summary>
    public IReadOnlyList<CodecLimitDto> CodecLimits { get; init => field = value ?? []; } = [];

    /// <summary>The HDR formats the device and its display can show. SDR is always assumed.</summary>
    public IReadOnlyList<HdrFormat> HdrFormats { get; init => field = value ?? []; } = [];

    /// <summary>The subtitle formats the device renders itself. Other subtitles are converted or burned in.</summary>
    public IReadOnlyList<string> SubtitleFormats { get; init => field = value ?? []; } = [];

    /// <summary>
    /// The text subtitle formats the device takes as a separate file (<c>vtt</c>, <c>srt</c>, <c>ass</c>). A text subtitle
    /// is then delivered as a file and never burned in; empty means the device takes none.
    /// </summary>
    public IReadOnlyList<string> ExternalSubtitleFormats { get; init => field = value ?? []; } = [];

    /// <summary>The largest video width the device plays, in pixels.</summary>
    public int? MaxWidth { get; init; }

    /// <summary>The largest video height the device plays, in pixels.</summary>
    public int? MaxHeight { get; init; }

    /// <summary>The highest overall bitrate the device plays, in bits per second.</summary>
    public long? MaxBitrate { get; init; }

    /// <summary>The largest number of audio channels the device or its audio output accepts.</summary>
    public int? MaxAudioChannels { get; init; }
}
