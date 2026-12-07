// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;

namespace Stratos.MediaEngine.Probing;

/// <summary>A stream of a probed file: Core's <see cref="MediaStream"/> plus what only the probe knows.</summary>
/// <param name="Stream">The stream as Core stores it.</param>
/// <param name="ChannelLayout">Audio: FFmpeg's channel layout (<c>stereo</c>, <c>5.1(side)</c>), or <c>null</c>.</param>
/// <param name="DolbyVisionProfile">Video: the Dolby Vision profile (5, 7, 8, ...) when the stream carries a Dolby Vision configuration, otherwise <c>null</c>.</param>
/// <param name="Rotation">Video: the rotation in degrees clockwise that a player applies, or <c>null</c> for none.</param>
/// <param name="IsInterlaced">Video: whether the frames are interlaced.</param>
/// <param name="IsAttachedPicture">Whether the stream is a cover picture inside the file (an MP3's album art) and not a video.</param>
public sealed record ProbedTrack(
    MediaStream Stream,
    string? ChannelLayout = null,
    int? DolbyVisionProfile = null,
    int? Rotation = null,
    bool IsInterlaced = false,
    bool IsAttachedPicture = false);
