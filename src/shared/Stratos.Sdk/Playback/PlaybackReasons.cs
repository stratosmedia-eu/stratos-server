// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Playback;

/// <summary>
/// The reason codes in <see cref="PlaybackInfoResponse.Reasons"/>: why the server did not choose
/// direct play.
/// </summary>
/// <remarks>
/// They are strings and not an enum so that a newer server can send a code an older client does not
/// know. Clients show or log unknown codes as they are.
/// </remarks>
public static class PlaybackReasons
{
    /// <summary>The device does not play the file's container.</summary>
    public const string ContainerNotSupported = "containerNotSupported";

    /// <summary>The device does not play the video codec.</summary>
    public const string VideoCodecNotSupported = "videoCodecNotSupported";

    /// <summary>The device does not play the video codec's profile.</summary>
    public const string VideoProfileNotSupported = "videoProfileNotSupported";

    /// <summary>The video codec level is above the device's limit.</summary>
    public const string VideoLevelNotSupported = "videoLevelNotSupported";

    /// <summary>The video resolution is above the device's limit.</summary>
    public const string VideoResolutionNotSupported = "videoResolutionNotSupported";

    /// <summary>The video bit depth is above the device's limit.</summary>
    public const string VideoBitDepthNotSupported = "videoBitDepthNotSupported";

    /// <summary>The video frame rate is above the device's limit.</summary>
    public const string VideoFrameRateNotSupported = "videoFrameRateNotSupported";

    /// <summary>The device cannot show the video's HDR format.</summary>
    public const string HdrFormatNotSupported = "hdrFormatNotSupported";

    /// <summary>The device does not play the audio codec.</summary>
    public const string AudioCodecNotSupported = "audioCodecNotSupported";

    /// <summary>The audio stream has more channels than the device accepts.</summary>
    public const string AudioChannelsNotSupported = "audioChannelsNotSupported";

    /// <summary>The file's bitrate is above the device's or the request's cap.</summary>
    public const string BitrateTooHigh = "bitrateTooHigh";

    /// <summary>The chosen subtitle stream is in a format the device cannot render, so it is burned into the video.</summary>
    public const string SubtitleFormatNotSupported = "subtitleFormatNotSupported";
}
