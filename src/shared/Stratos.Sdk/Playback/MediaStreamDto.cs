// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Playback;

/// <summary>
/// One video, audio, or subtitle stream of a media file. Members that do not apply to the stream's
/// kind are omitted.
/// </summary>
public sealed record MediaStreamDto
{
    /// <summary>The index of the stream inside the file. Used to select audio and subtitle streams.</summary>
    public required int Index { get; init; }

    /// <summary>Whether this is a video, audio, or subtitle stream.</summary>
    public required MediaStreamKind Kind { get; init; }

    /// <summary>The codec, as its lowercase FFmpeg name, for example <c>hevc</c>, <c>eac3</c>, or <c>subrip</c>.</summary>
    public required string Codec { get; init; }

    /// <summary>The codec profile, for example <c>Main 10</c>.</summary>
    public string? Profile { get; init; }

    /// <summary>The codec level as FFmpeg reports it, for example 153 for HEVC level 5.1.</summary>
    public int? Level { get; init; }

    /// <summary>The bitrate, in bits per second.</summary>
    public long? Bitrate { get; init; }

    /// <summary>
    /// The language as the file names it, in lower case, for example <c>eng</c> or <c>pt-br</c>. For display and for
    /// APIs that imitate another server; players and track choice use <see cref="LanguageTag"/>.
    /// </summary>
    public string? Language { get; init; }

    /// <summary>
    /// The language as an IETF BCP 47 tag such as <c>en</c> or <c>pt-BR</c>, for HLS and track choice. The same value as
    /// <see cref="Language"/> until the server normalises it.
    /// </summary>
    public string? LanguageTag { get; init; }

    /// <summary>The title stored in the file, for example "Director's commentary".</summary>
    public string? Title { get; init; }

    /// <summary>Whether the file marks this stream as the default of its kind.</summary>
    public bool IsDefault { get; init; }

    /// <summary>Whether this is a forced subtitle stream.</summary>
    public bool IsForced { get; init; }

    /// <summary>Whether this subtitle is for the deaf and hard of hearing (SDH), as its file name or the file says.</summary>
    public bool IsHearingImpaired { get; init; }

    /// <summary>
    /// Whether this subtitle is a picture (VobSub, PGS, DVB), which the server cannot send as text: the client draws it
    /// itself or the server burns it into the video.
    /// </summary>
    public bool NeedsBurnIn { get; init; }

    /// <summary>Whether the stream comes from a separate file next to the media file.</summary>
    public bool IsExternal { get; init; }

    /// <summary>Video: the width, in pixels.</summary>
    public int? Width { get; init; }

    /// <summary>Video: the height, in pixels.</summary>
    public int? Height { get; init; }

    /// <summary>Video: the frame rate, in frames per second.</summary>
    public double? FrameRate { get; init; }

    /// <summary>Video: the bit depth per color channel.</summary>
    public int? BitDepth { get; init; }

    /// <summary>Video: the dynamic range format.</summary>
    public HdrFormat? Hdr { get; init; }

    /// <summary>Audio: the number of channels.</summary>
    public int? Channels { get; init; }

    /// <summary>Audio: the sample rate, in hertz.</summary>
    public int? SampleRate { get; init; }

    /// <summary>Video: the colour primaries, for example <c>bt2020</c>.</summary>
    public string? ColorPrimaries { get; init; }

    /// <summary>Video: the transfer characteristics, for example <c>smpte2084</c> (PQ, HDR10) or <c>arib-std-b67</c> (HLG).</summary>
    public string? ColorTransfer { get; init; }

    /// <summary>Video: the colour matrix, for example <c>bt2020nc</c>.</summary>
    public string? ColorMatrix { get; init; }

    /// <summary>Video: the colour range, <c>limited</c> or <c>full</c>.</summary>
    public string? ColorRange { get; init; }

    /// <summary>Video: the chroma subsampling, for example <c>4:2:0</c>.</summary>
    public string? ChromaSubsampling { get; init; }

    /// <summary>Video: the codec tag the container stores, for example <c>hvc1</c> or <c>hev1</c>. Decides direct play on some clients.</summary>
    public string? CodecTag { get; init; }

    /// <summary>Video: the number of reference frames the codec uses.</summary>
    public int? ReferenceFrames { get; init; }

    /// <summary>Audio: the channel layout, for example <c>5.1(side)</c>.</summary>
    public string? ChannelLayout { get; init; }
}
