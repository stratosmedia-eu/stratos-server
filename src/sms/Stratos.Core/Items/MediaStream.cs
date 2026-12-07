// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using Stratos.Core.Results;
using Stratos.Sdk.Playback;

namespace Stratos.Core.Items;

/// <summary>
/// One video, audio, or subtitle stream inside the file of an item, as the probe found it. A value
/// object owned by its <see cref="MediaItem"/>; two streams with the same facts are equal.
/// </summary>
/// <remarks>
/// Members that only one kind of stream has are <c>null</c> on the others, and <see cref="Create"/>
/// rejects them there.
/// </remarks>
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "'Media stream' is the domain term (plan, SDK MediaStreamDto, FFmpeg); the type is not a System.IO.Stream and the name never appears without 'Media'.")]
public sealed record MediaStream
{
    /// <summary>The largest number of characters in a codec name or a codec profile.</summary>
    public const int MaxCodecLength = 64;

    /// <summary>The largest number of characters in a language tag.</summary>
    public const int MaxLanguageLength = 35;

    /// <summary>The largest number of characters in a stream title.</summary>
    public const int MaxTitleLength = 500;

    private MediaStream(int index, MediaStreamKind kind, string codec)
    {
        Index = index;
        Kind = kind;
        Codec = codec;
    }

    /// <summary>Gets the index of the stream inside the file. Used to select audio and subtitle streams.</summary>
    public int Index { get; }

    /// <summary>Gets whether this is a video, audio, or subtitle stream.</summary>
    public MediaStreamKind Kind { get; }

    /// <summary>Gets the codec name in lower case, as FFmpeg writes it (<c>hevc</c>, <c>eac3</c>, <c>subrip</c>).</summary>
    public string Codec { get; }

    /// <summary>Gets the codec profile (<c>Main 10</c>, <c>High</c>), or <c>null</c> when unknown.</summary>
    public string? Profile { get; private init; }

    /// <summary>Gets the codec level as FFmpeg reports it (<c>41</c> for H.264 level 4.1), or <c>null</c> when unknown.</summary>
    public int? Level { get; private init; }

    /// <summary>Gets the bitrate in bits per second, or <c>null</c> when unknown.</summary>
    public long? Bitrate { get; private init; }

    /// <summary>Gets the language tag in lower case (<c>eng</c>, <c>pt-br</c>), or <c>null</c> when the file names none.</summary>
    public string? Language { get; private init; }

    /// <summary>Gets the title the file gives the stream (<c>Director's commentary</c>), or <c>null</c>.</summary>
    public string? Title { get; private init; }

    /// <summary>Gets a value indicating whether the file marks this stream as the default of its kind.</summary>
    public bool IsDefault { get; private init; }

    /// <summary>Gets a value indicating whether this is a forced subtitle stream. Subtitle streams only.</summary>
    public bool IsForced { get; private init; }

    /// <summary>Gets the width in pixels. Video streams only.</summary>
    public int? Width { get; private init; }

    /// <summary>Gets the height in pixels. Video streams only.</summary>
    public int? Height { get; private init; }

    /// <summary>Gets the frame rate in frames per second. Video streams only.</summary>
    public double? FrameRate { get; private init; }

    /// <summary>Gets the bit depth per color channel. Video streams only.</summary>
    public int? BitDepth { get; private init; }

    /// <summary>Gets the dynamic-range format. Video streams only.</summary>
    public HdrFormat? Hdr { get; private init; }

    /// <summary>Gets the number of audio channels. Audio streams only.</summary>
    public int? Channels { get; private init; }

    /// <summary>Gets the sample rate in hertz. Audio streams only.</summary>
    public int? SampleRate { get; private init; }

    /// <summary>Gets the colour primaries, such as <c>bt709</c>. Video streams only.</summary>
    public string? ColorPrimaries { get; private init; }

    /// <summary>Gets the transfer characteristics, such as <c>smpte2084</c>. Video streams only.</summary>
    public string? ColorTransfer { get; private init; }

    /// <summary>Gets the colour matrix (the colour space), such as <c>bt709</c>. Video streams only.</summary>
    public string? ColorMatrix { get; private init; }

    /// <summary>Gets the colour range: <c>limited</c> or <c>full</c>. Video streams only.</summary>
    public string? ColorRange { get; private init; }

    /// <summary>Gets the chroma subsampling, such as <c>4:2:0</c>. Video streams only.</summary>
    public string? ChromaSubsampling { get; private init; }

    /// <summary>Gets the codec tag the container stores, such as <c>hvc1</c> or <c>hev1</c>. Video streams only.</summary>
    public string? CodecTag { get; private init; }

    /// <summary>Gets the number of reference frames the codec uses. Video streams only.</summary>
    public int? ReferenceFrames { get; private init; }

    /// <summary>Gets the channel layout, such as <c>5.1(side)</c>. Audio streams only.</summary>
    public string? ChannelLayout { get; private init; }

    /// <summary>Gets the language as a BCP-47 tag, the same value as <see cref="Language"/> until the language model is decided.</summary>
    public string? LanguageTag { get; private init; }

    /// <summary>Creates a stream description from probe output or from stored data.</summary>
    /// <param name="index">The index of the stream inside the file.</param>
    /// <param name="kind">Whether this is a video, audio, or subtitle stream.</param>
    /// <param name="codec">The codec name. It is trimmed and converted to lower case.</param>
    /// <param name="profile">The codec profile. Blank counts as unknown.</param>
    /// <param name="level">The codec level as FFmpeg reports it.</param>
    /// <param name="bitrate">The bitrate in bits per second.</param>
    /// <param name="language">The language tag. Blank counts as none; it is converted to lower case.</param>
    /// <param name="title">The title the file gives the stream. Blank counts as none.</param>
    /// <param name="isDefault">Whether the file marks this stream as the default of its kind.</param>
    /// <param name="isForced">Whether this is a forced subtitle stream.</param>
    /// <param name="width">Video: the width in pixels.</param>
    /// <param name="height">Video: the height in pixels.</param>
    /// <param name="frameRate">Video: the frame rate in frames per second.</param>
    /// <param name="bitDepth">Video: the bit depth per color channel.</param>
    /// <param name="hdr">Video: the dynamic-range format.</param>
    /// <param name="channels">Audio: the number of channels.</param>
    /// <param name="sampleRate">Audio: the sample rate in hertz.</param>
    /// <param name="colorPrimaries">Video: the colour primaries. Blank counts as unknown.</param>
    /// <param name="colorTransfer">Video: the transfer characteristics. Blank counts as unknown.</param>
    /// <param name="colorMatrix">Video: the colour matrix. Blank counts as unknown.</param>
    /// <param name="colorRange">Video: <c>limited</c> or <c>full</c>. Blank counts as unknown.</param>
    /// <param name="chromaSubsampling">Video: the chroma subsampling. Blank counts as unknown.</param>
    /// <param name="codecTag">Video: the codec tag. Blank counts as unknown.</param>
    /// <param name="referenceFrames">Video: the number of reference frames, not negative.</param>
    /// <param name="channelLayout">Audio: the channel layout. Blank counts as unknown.</param>
    /// <returns>The stream, or one of the errors in <see cref="MediaStreamErrors"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="kind"/> or <paramref name="hdr"/> is not a defined value.
    /// </exception>
    public static Result<MediaStream> Create(
        int index,
        MediaStreamKind kind,
        string? codec,
        string? profile = null,
        int? level = null,
        long? bitrate = null,
        string? language = null,
        string? title = null,
        bool isDefault = false,
        bool isForced = false,
        int? width = null,
        int? height = null,
        double? frameRate = null,
        int? bitDepth = null,
        HdrFormat? hdr = null,
        int? channels = null,
        int? sampleRate = null,
        string? colorPrimaries = null,
        string? colorTransfer = null,
        string? colorMatrix = null,
        string? colorRange = null,
        string? chromaSubsampling = null,
        string? codecTag = null,
        int? referenceFrames = null,
        string? channelLayout = null)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown stream kind.");
        }

        if (hdr is { } format && !Enum.IsDefined(format))
        {
            throw new ArgumentOutOfRangeException(nameof(hdr), hdr, "Unknown HDR format.");
        }

        if (index < 0)
        {
            return MediaStreamErrors.IndexInvalid;
        }

        var validCodec = DomainRules.NormalizeText(codec, MaxCodecLength)?.ToLowerInvariant();
        if (validCodec is null || validCodec.Any(char.IsWhiteSpace))
        {
            return MediaStreamErrors.CodecInvalid;
        }

        var validLanguage = string.IsNullOrWhiteSpace(language) ? null : language.Trim().ToLowerInvariant();
        if (validLanguage is not null && !IsLanguageTag(validLanguage))
        {
            return MediaStreamErrors.LanguageInvalid;
        }

        var error = CheckText(profile, MaxCodecLength, nameof(profile))
            ?? CheckText(title, MaxTitleLength, nameof(title))
            ?? CheckPositive(level, nameof(level))
            ?? CheckPositive(bitrate, nameof(bitrate))
            ?? CheckPositive(width, nameof(width))
            ?? CheckPositive(height, nameof(height))
            ?? CheckPositive(frameRate, nameof(frameRate))
            ?? CheckPositive(bitDepth, nameof(bitDepth))
            ?? CheckPositive(channels, nameof(channels))
            ?? CheckPositive(sampleRate, nameof(sampleRate))
            ?? CheckKind(kind, MediaStreamKind.Video, width is not null, nameof(width))
            ?? CheckKind(kind, MediaStreamKind.Video, height is not null, nameof(height))
            ?? CheckKind(kind, MediaStreamKind.Video, frameRate is not null, nameof(frameRate))
            ?? CheckKind(kind, MediaStreamKind.Video, bitDepth is not null, nameof(bitDepth))
            ?? CheckKind(kind, MediaStreamKind.Video, hdr is not null, nameof(hdr))
            ?? CheckKind(kind, MediaStreamKind.Audio, channels is not null, nameof(channels))
            ?? CheckKind(kind, MediaStreamKind.Audio, sampleRate is not null, nameof(sampleRate))
            ?? CheckKind(kind, MediaStreamKind.Subtitle, isForced, nameof(isForced))
            ?? CheckText(colorPrimaries, MaxCodecLength, nameof(colorPrimaries))
            ?? CheckText(colorTransfer, MaxCodecLength, nameof(colorTransfer))
            ?? CheckText(colorMatrix, MaxCodecLength, nameof(colorMatrix))
            ?? CheckText(chromaSubsampling, MaxCodecLength, nameof(chromaSubsampling))
            ?? CheckText(codecTag, MaxCodecLength, nameof(codecTag))
            ?? CheckText(channelLayout, MaxCodecLength, nameof(channelLayout))
            ?? CheckColorRange(colorRange)
            ?? (referenceFrames < 0 ? MediaStreamErrors.ValueInvalid(nameof(referenceFrames)) : null)
            ?? CheckKind(kind, MediaStreamKind.Video, !string.IsNullOrWhiteSpace(colorPrimaries), nameof(colorPrimaries))
            ?? CheckKind(kind, MediaStreamKind.Video, !string.IsNullOrWhiteSpace(colorTransfer), nameof(colorTransfer))
            ?? CheckKind(kind, MediaStreamKind.Video, !string.IsNullOrWhiteSpace(colorMatrix), nameof(colorMatrix))
            ?? CheckKind(kind, MediaStreamKind.Video, !string.IsNullOrWhiteSpace(colorRange), nameof(colorRange))
            ?? CheckKind(kind, MediaStreamKind.Video, !string.IsNullOrWhiteSpace(chromaSubsampling), nameof(chromaSubsampling))
            ?? CheckKind(kind, MediaStreamKind.Video, !string.IsNullOrWhiteSpace(codecTag), nameof(codecTag))
            ?? CheckKind(kind, MediaStreamKind.Video, referenceFrames is not null, nameof(referenceFrames))
            ?? CheckKind(kind, MediaStreamKind.Audio, !string.IsNullOrWhiteSpace(channelLayout), nameof(channelLayout));
        if (error is not null)
        {
            return error;
        }

        return new MediaStream(index, kind, validCodec)
        {
            Profile = string.IsNullOrWhiteSpace(profile) ? null : profile.Trim(),
            Level = level,
            Bitrate = bitrate,
            Language = validLanguage,
            Title = string.IsNullOrWhiteSpace(title) ? null : title.Trim(),
            IsDefault = isDefault,
            IsForced = isForced,
            Width = width,
            Height = height,
            FrameRate = frameRate,
            BitDepth = bitDepth,
            Hdr = hdr,
            Channels = channels,
            SampleRate = sampleRate,
            ColorPrimaries = Known(colorPrimaries),
            ColorTransfer = Known(colorTransfer),
            ColorMatrix = Known(colorMatrix),
            ColorRange = Known(colorRange),
            ChromaSubsampling = Known(chromaSubsampling),
            CodecTag = Known(codecTag),
            ReferenceFrames = referenceFrames,
            ChannelLayout = Known(channelLayout),
            LanguageTag = validLanguage,
        };
    }

    private static string? Known(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static Error? CheckColorRange(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Trim() is "limited" or "full"
            ? null
            : MediaStreamErrors.ValueInvalid("colorRange");

    private static bool IsLanguageTag(string language) =>
        language.Length <= MaxLanguageLength
        && language.All(character => char.IsAsciiLetterOrDigit(character) || character == '-');

    private static Error? CheckText(string? value, int maxLength, string field) =>
        string.IsNullOrWhiteSpace(value) || DomainRules.NormalizeText(value, maxLength) is not null
            ? null
            : MediaStreamErrors.TextInvalid(field);

    private static Error? CheckPositive(double? value, string field) =>
        value is null or (> 0 and < double.PositiveInfinity) ? null : MediaStreamErrors.ValueInvalid(field);

    private static Error? CheckKind(MediaStreamKind kind, MediaStreamKind only, bool isSet, string field) =>
        isSet && kind != only ? MediaStreamErrors.NotApplicable(field, kind) : null;
}
