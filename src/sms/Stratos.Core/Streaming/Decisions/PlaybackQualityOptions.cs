// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Playback;

namespace Stratos.Core.Streaming.Decisions;

/// <summary>
/// The quality steps offered for an item (UI-IMPL-06, owner O-5): the same ladder <see cref="PlaybackDecider"/> transcodes
/// to, cut to what the file can reach. A client sends a step's <see cref="QualityOptionDto.MaxBitrate"/> as
/// <c>PlaybackInfoRequest.MaxBitrate</c> and the decider answers with that tier.
/// </summary>
public static class PlaybackQualityOptions
{
    /// <summary>Builds the steps for a file.</summary>
    /// <param name="source">The item's file.</param>
    /// <returns>
    /// <c>auto</c>; <c>original</c> when the file's bitrate is known (capped at it, so a device that can play the file gets
    /// it unchanged); then the ladder tiers from the highest down that are not larger than the picture and, when the file's
    /// bitrate is known, below it. A file without a probed picture offers <c>auto</c> and <c>original</c> only.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> is <c>null</c>.</exception>
    public static QualityOptionsResponse For(PlaybackSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var options = new List<QualityOptionDto> { new("auto", QualityOptionKind.Auto) };
        var video = source.Streams.FirstOrDefault(stream => stream.Kind == MediaStreamKind.Video && !stream.IsExternal);
        var bitrate = source.Bitrate;
        if (bitrate is > 0)
        {
            options.Add(new QualityOptionDto("original", QualityOptionKind.Original, video?.Height, bitrate));
        }

        if (video is { Height: { } height, Width: { } width })
        {
            options.AddRange(PlaybackDecider.Ladder
                .Where(step => step.Height <= height && step.Width <= width && (bitrate is not > 0 || step.Bitrate < bitrate))
                .OrderByDescending(step => step.Bitrate)
                .Select(step => new QualityOptionDto(step.Name, QualityOptionKind.Cap, step.Height, step.Bitrate)));
        }

        return new QualityOptionsResponse(options);
    }
}
