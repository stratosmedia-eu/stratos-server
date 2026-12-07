// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Hls;

/// <summary>
/// The video bitrate an HLS transcode aims for, by the height of the picture it writes (GAPS #117).
/// </summary>
/// <remarks>
/// <para>
/// The device's bitrate cap (<c>PlaybackDecision.MaxBitrate</c>) says what a device can take, not what a transcode
/// needs: the Android TV profile allows 120 Mbit/s, and a hardware encoder given that as its target fills it
/// (90 MB per 6-second segment), which a Wi-Fi TV cannot fetch after a seek. The target is therefore the smallest of the
/// cap, the source's own video bitrate (re-encoding to H.264 never needs more than the source had) and this ladder.
/// </para>
/// <para>
/// The ladder values are common streaming-service H.264 targets for good quality (Apple's HLS authoring guidance and
/// the usual 4K 25, 1080p 12, 720p 5, 480p 2 Mbit/s tiers), rounded; they are a default, not a promise. A per-profile
/// quality setting is a later task: <see cref="TargetFor"/> is the one place that would take it.
/// </para>
/// </remarks>
public static class HlsBitrateLadder
{
    /// <summary>Gets the target above 1440 lines (2160p): 25 Mbit/s.</summary>
    public const long Uhd2160 = 25_000_000;

    /// <summary>Gets the target above 1080 lines up to 1440 lines (1440p): 16 Mbit/s.</summary>
    public const long Qhd1440 = 16_000_000;

    /// <summary>Gets the target above 720 lines up to 1080 lines (1080p): 12 Mbit/s.</summary>
    public const long Hd1080 = 12_000_000;

    /// <summary>Gets the target above 480 lines up to 720 lines (720p): 5 Mbit/s.</summary>
    public const long Hd720 = 5_000_000;

    /// <summary>Gets the target at 480 lines and below: 2 Mbit/s.</summary>
    public const long Sd480 = 2_000_000;

    /// <summary>Gets the ladder step for a picture height.</summary>
    /// <param name="heightPixels">The height of the transcoded picture in pixels.</param>
    /// <returns>The target in bits per second.</returns>
    public static long ForHeight(int heightPixels) => heightPixels switch
    {
        > 1440 => Uhd2160,
        > 1080 => Qhd1440,
        > 720 => Hd1080,
        > 480 => Hd720,
        _ => Sd480,
    };

    /// <summary>Gets the video bitrate a transcode aims for.</summary>
    /// <param name="videoBudgetBps">The device cap minus the audio bitrate, in bits per second.</param>
    /// <param name="sourceVideoBitrateBps">The source video's bitrate, or <c>null</c> when unknown.</param>
    /// <param name="sourceHeight">The source picture height, or <c>null</c> when unknown.</param>
    /// <param name="limitHeight">The device's largest picture height, or <c>null</c> for none.</param>
    /// <returns>
    /// The smallest of the budget, the source bitrate and the ladder step of the output height. The output height is the
    /// smaller of the source and the limit (the scaler never enlarges); with neither known, 1080p is assumed.
    /// </returns>
    public static long TargetFor(long videoBudgetBps, long? sourceVideoBitrateBps, int? sourceHeight, int? limitHeight)
    {
        var outputHeight = Math.Min(sourceHeight ?? int.MaxValue, limitHeight ?? int.MaxValue);
        var step = ForHeight(outputHeight == int.MaxValue ? 1080 : outputHeight);
        var target = Math.Min(videoBudgetBps, step);
        return sourceVideoBitrateBps is > 0 ? Math.Min(target, sourceVideoBitrateBps.Value) : target;
    }
}
