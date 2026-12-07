// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>
/// What a Jellyfin app can play (Jellyfin's <c>DeviceProfile</c>, the parts the playback decision reads). Field names and
/// value spellings from JFC-R3 and Jellyfin's model at the pinned commit; enum-like fields are kept as text, so an
/// unknown value is ignored instead of failing the request.
/// </summary>
internal sealed record JellyfinDeviceProfile
{
    /// <summary>Gets the profile's name, for the log.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the highest bitrate for a stream, in bits per second.</summary>
    public long? MaxStreamingBitrate { get; init; }

    /// <summary>Gets the combinations the app plays as files.</summary>
    public IReadOnlyList<JellyfinDirectPlayProfile>? DirectPlayProfiles { get; init; }

    /// <summary>Gets what the app accepts from a transcode.</summary>
    public IReadOnlyList<JellyfinTranscodingProfile>? TranscodingProfiles { get; init; }

    /// <summary>Gets the limits per codec.</summary>
    public IReadOnlyList<JellyfinCodecProfile>? CodecProfiles { get; init; }

    /// <summary>Gets how the app takes each subtitle format.</summary>
    public IReadOnlyList<JellyfinSubtitleProfile>? SubtitleProfiles { get; init; }
}

/// <summary>One container and codec combination the app plays as a file.</summary>
/// <param name="Container">Comma-separated containers (<c>mp4,m4v</c>).</param>
/// <param name="VideoCodec">Comma-separated video codecs; empty means any.</param>
/// <param name="AudioCodec">Comma-separated audio codecs; empty means any.</param>
/// <param name="Type"><c>Video</c> or <c>Audio</c>.</param>
internal sealed record JellyfinDirectPlayProfile(string? Container, string? VideoCodec, string? AudioCodec, string? Type);

/// <summary>What the app accepts from a transcode.</summary>
/// <param name="Container">The container (<c>ts</c>, <c>mp4</c>).</param>
/// <param name="Type"><c>Video</c> or <c>Audio</c>.</param>
/// <param name="VideoCodec">Comma-separated video codecs, most preferred first.</param>
/// <param name="AudioCodec">Comma-separated audio codecs, most preferred first.</param>
/// <param name="Protocol"><c>hls</c> or <c>http</c>.</param>
/// <param name="MaxAudioChannels">The most audio channels, as text.</param>
internal sealed record JellyfinTranscodingProfile(string? Container, string? Type, string? VideoCodec, string? AudioCodec, string? Protocol, string? MaxAudioChannels);

/// <summary>Limits for one kind of codec.</summary>
/// <param name="Type"><c>Video</c>, <c>VideoAudio</c> or <c>Audio</c>.</param>
/// <param name="Codec">Comma-separated codecs; empty means every codec of the type.</param>
/// <param name="Conditions">The limits.</param>
internal sealed record JellyfinCodecProfile(string? Type, string? Codec, IReadOnlyList<JellyfinProfileCondition>? Conditions);

/// <summary>One limit.</summary>
/// <param name="Condition"><c>LessThanEqual</c>, <c>EqualsAny</c>, <c>Equals</c>, <c>NotEquals</c>, <c>GreaterThanEqual</c>.</param>
/// <param name="Property"><c>Width</c>, <c>Height</c>, <c>VideoLevel</c>, <c>VideoBitDepth</c>, <c>VideoProfile</c>, <c>VideoRangeType</c>, <c>VideoFramerate</c>, <c>VideoBitrate</c>, <c>AudioChannels</c>, …</param>
/// <param name="Value">The value; <c>|</c> separates the values of <c>EqualsAny</c>.</param>
internal sealed record JellyfinProfileCondition(string? Condition, string? Property, string? Value);

/// <summary>How the app takes one subtitle format.</summary>
/// <param name="Format">The format (<c>srt</c>, <c>ass</c>, <c>pgssub</c>, …).</param>
/// <param name="Method"><c>Embed</c>, <c>External</c>, <c>Encode</c> (burn in), <c>Hls</c>.</param>
internal sealed record JellyfinSubtitleProfile(string? Format, string? Method);
