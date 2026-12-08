// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>The body of <c>POST /Items/{id}/PlaybackInfo</c> (Jellyfin's <c>PlaybackInfoDto</c>, the parts Stratos reads).</summary>
internal sealed record PlaybackInfoDto
{
    /// <summary>Gets the bitrate cap of this playback, in bits per second.</summary>
    public long? MaxStreamingBitrate { get; init; }

    /// <summary>Gets where playback starts, in ticks (100 ns).</summary>
    public long? StartTimeTicks { get; init; }

    /// <summary>Gets the requested media source identifier.</summary>
    public string? MediaSourceId { get; init; }

    /// <summary>Gets the chosen audio stream.</summary>
    public int? AudioStreamIndex { get; init; }

    /// <summary>Gets the chosen subtitle stream; -1 means none.</summary>
    public int? SubtitleStreamIndex { get; init; }

    /// <summary>Gets the most audio channels.</summary>
    public int? MaxAudioChannels { get; init; }

    /// <summary>Gets what the app can play.</summary>
    public JellyfinDeviceProfile? DeviceProfile { get; init; }

    /// <summary>Gets whether the app may play the file directly. Default <c>true</c>.</summary>
    public bool? EnableDirectPlay { get; init; }

    /// <summary>Gets whether the server may convert the file. Default <c>true</c>.</summary>
    public bool? EnableTranscoding { get; init; }
}
