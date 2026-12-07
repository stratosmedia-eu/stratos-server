// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Playback;

namespace Stratos.Core.Streaming.Decisions;

/// <summary>
/// Narrows a device profile to what the device reports it decodes (GAPS #71): the smaller of each limit, and only the
/// codecs and HDR formats both name. A static profile assumes typical hardware (the Android TV profile assumes 4K
/// HDR10); the report is what this device has (SPK-01: the 2015 Bravia decodes at most 1920×1088).
/// </summary>
public static class DeviceCapabilityLimits
{
    private static readonly StringComparer _names = StringComparer.OrdinalIgnoreCase;

    /// <summary>Applies a device's report to its profile.</summary>
    /// <param name="profile">The device profile of the request.</param>
    /// <param name="capabilities">What the device reports; <c>null</c> leaves the profile as it is.</param>
    /// <returns>The narrowed profile; never wider than <paramref name="profile"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="profile"/> is <c>null</c>.</exception>
    public static DeviceProfileDto Apply(DeviceProfileDto profile, DeviceCapabilitiesDto? capabilities)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (capabilities is null)
        {
            return profile;
        }

        var result = profile;
        if (capabilities.VideoCodecs.Count > 0)
        {
            var reported = capabilities.VideoCodecs.Where(each => each?.Codec is not null).ToArray();
            bool Decodes(string codec) => reported.Any(each => _names.Equals(each.Codec, codec));
            var limits = profile.DirectPlay.SelectMany(each => each.VideoCodecs)
                .Concat(profile.TranscodeVideoCodecs)
                .Concat(profile.CodecLimits.Select(each => each.Codec))
                .Where(Decodes)
                .Distinct(_names)
                .Select(codec => Narrow(
                    codec,
                    profile.CodecLimits.FirstOrDefault(each => _names.Equals(each.Codec, codec)),
                    reported.First(each => _names.Equals(each.Codec, codec))))
                .ToArray();
            result = result with
            {
                // An entry for audio-only files (no video codecs) stays; a video entry left without codecs goes.
                DirectPlay = [.. profile.DirectPlay
                    .Where(each => each.VideoCodecs.Count == 0 || each.VideoCodecs.Any(Decodes))
                    .Select(each => each.VideoCodecs.Count == 0 ? each : each with { VideoCodecs = [.. each.VideoCodecs.Where(Decodes)] })],
                TranscodeVideoCodecs = [.. profile.TranscodeVideoCodecs.Where(Decodes)],
                CodecLimits = limits,
            };
        }

        if (capabilities.HdrFormats is { } hdr)
        {
            result = result with { HdrFormats = [.. profile.HdrFormats.Where(hdr.Contains)] };
        }

        var audio = ActiveAudio(capabilities);
        if (capabilities.AudioCodecs.Count > 0)
        {
            bool Plays(string codec) => audio.Any(each => _names.Equals(each.Codec, codec));
            result = result with
            {
                DirectPlay = [.. result.DirectPlay.Select(each => each with { AudioCodecs = [.. each.AudioCodecs.Where(Plays)] })],
                TranscodeAudioCodecs = [.. profile.TranscodeAudioCodecs.Where(Plays)],
            };
        }

        return result;
    }

    /// <summary>The most channels a device reports for one audio codec.</summary>
    /// <param name="capabilities">What the device reports; may be <c>null</c>.</param>
    /// <param name="codec">The audio codec, as its FFmpeg name.</param>
    /// <returns>The channel limit, or <c>null</c> when the report sets none for the codec.</returns>
    public static int? MaxChannels(DeviceCapabilitiesDto? capabilities, string? codec)
    {
        if (capabilities is null || codec is null)
        {
            return null;
        }

        var entries = ActiveAudio(capabilities).Where(each => _names.Equals(each.Codec, codec)).ToArray();

        // Unknown for any entry (or no entry at all): no limit from the report.
        return entries.Length == 0 || entries.Any(each => each.MaxChannels is null) ? null : entries.Max(each => each.MaxChannels);
    }

    private static AudioCodecCapabilityDto[] ActiveAudio(DeviceCapabilitiesDto capabilities) =>
        [.. capabilities.AudioCodecs.Where(each => each?.Codec is not null && (!each.Passthrough || capabilities.Passthrough))];

    private static CodecLimitDto Narrow(string codec, CodecLimitDto? profile, CodecLimitDto device) => new(
        codec,
        Min(profile?.MaxWidth, device.MaxWidth),
        Min(profile?.MaxHeight, device.MaxHeight),
        Min(profile?.MaxBitDepth, device.MaxBitDepth),
        Min(profile?.MaxLevel, device.MaxLevel),
        Min(profile?.MaxFrameRate, device.MaxFrameRate),
        Min(profile?.MaxBitrate, device.MaxBitrate),
        (profile?.Profiles, device.Profiles) switch
        {
            ({ } a, { } b) => [.. a.Where(name => b.Contains(name, _names))],
            (var a, var b) => a ?? b,
        });

    private static int? Min(int? a, int? b) => a is null ? b : b is null ? a : Math.Min(a.Value, b.Value);

    private static long? Min(long? a, long? b) => a is null ? b : b is null ? a : Math.Min(a.Value, b.Value);

    private static double? Min(double? a, double? b) => a is null ? b : b is null ? a : Math.Min(a.Value, b.Value);
}
