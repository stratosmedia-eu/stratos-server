// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Playback;

/// <summary>
/// The body of <c>POST /api/v1/items/{id}/playback-info</c>: asks how this device can play the item.
/// </summary>
/// <param name="DeviceProfile">What the device can play.</param>
/// <param name="StartPositionMs">
/// Where playback will start, in milliseconds. A transcode starts there instead of at the beginning.
/// </param>
/// <param name="AudioStreamIndex">The audio stream the user chose. Omitted to let the server pick.</param>
/// <param name="SubtitleStreamIndex">The subtitle stream the user chose. Omitted for no subtitles.</param>
/// <param name="MaxBitrate">
/// A bitrate cap for this playback, in bits per second: the user's quality setting or the measured
/// connection speed. It overrides a higher value in the device profile.
/// </param>
/// <param name="DeviceCapabilities">
/// What the device reports it decodes (GAPS #71). Omitted when the app has not measured it; the server then uses the
/// device profile alone.
/// </param>
public sealed record PlaybackInfoRequest(
    DeviceProfileDto DeviceProfile,
    long? StartPositionMs = null,
    int? AudioStreamIndex = null,
    int? SubtitleStreamIndex = null,
    long? MaxBitrate = null,
    DeviceCapabilitiesDto? DeviceCapabilities = null);
