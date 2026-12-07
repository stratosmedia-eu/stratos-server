// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaEngine.Ffmpeg;

/// <summary>Where to look for FFmpeg and ffprobe: the <c>Ffmpeg</c> configuration section.</summary>
/// <remarks>
/// The order is: <see cref="Path"/> (configuration), then the <c>STRATOS_FFMPEG_PATH</c> environment variable,
/// then <see cref="BundledDir"/>, then <c>jellyfin-ffmpeg</c> in its standard system location, then the <c>PATH</c>.
/// A path from the first two is explicit: when it is set but unusable, discovery reports that and does not fall back to another copy.
/// </remarks>
public sealed class FfmpegOptions
{
    /// <summary>The name of the configuration section.</summary>
    public const string SectionName = "Ffmpeg";

    /// <summary>The name of the environment variable that holds an explicit FFmpeg location.</summary>
    public const string EnvironmentVariable = "STRATOS_FFMPEG_PATH";

    /// <summary>Gets or sets the FFmpeg executable, or the directory that holds <c>ffmpeg</c> and <c>ffprobe</c>.</summary>
    public string? Path { get; set; }

    /// <summary>Gets or sets the ffprobe executable. Empty means the one next to FFmpeg (or on the <c>PATH</c>).</summary>
    public string? ProbePath { get; set; }

    /// <summary>Gets or sets the directory a build ships FFmpeg in. Empty means <c>ffmpeg</c> below the application directory.</summary>
    public string? BundledDir { get; set; }
}
