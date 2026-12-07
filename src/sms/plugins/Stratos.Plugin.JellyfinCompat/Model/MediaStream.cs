// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, the fields the browsing clients read, 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Model/Entities/MediaStream.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>One stream of a media file.</summary>
/// <param name="Index">The index of the stream in the file.</param>
/// <param name="Type">"Video", "Audio" or "Subtitle".</param>
/// <param name="Codec">The codec, lower case.</param>
internal sealed record MediaStream(int Index, string Type, string Codec)
{
    /// <summary>Gets the language code.</summary>
    public string? Language { get; init; }

    /// <summary>Gets the title the file gives the stream.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the text a client shows for the stream.</summary>
    public string? DisplayTitle { get; init; }

    /// <summary>Gets the codec profile.</summary>
    public string? Profile { get; init; }

    /// <summary>Gets the codec level.</summary>
    public double? Level { get; init; }

    /// <summary>Gets the bit rate in bits per second.</summary>
    public int? BitRate { get; init; }

    /// <summary>Gets the bit depth.</summary>
    public int? BitDepth { get; init; }

    /// <summary>Gets the width in pixels.</summary>
    public int? Width { get; init; }

    /// <summary>Gets the height in pixels.</summary>
    public int? Height { get; init; }

    /// <summary>Gets the average frame rate.</summary>
    public float? AverageFrameRate { get; init; }

    /// <summary>Gets the real frame rate.</summary>
    public float? RealFrameRate { get; init; }

    /// <summary>Gets "SDR" or "HDR" for a video stream.</summary>
    public string? VideoRange { get; init; }

    /// <summary>Gets the number of audio channels.</summary>
    public int? Channels { get; init; }

    /// <summary>Gets the sample rate in Hz.</summary>
    public int? SampleRate { get; init; }

    /// <summary>Gets a value indicating whether the stream is the default of its kind.</summary>
    public bool IsDefault { get; init; }

    /// <summary>Gets a value indicating whether the stream is forced.</summary>
    public bool IsForced { get; init; }

    /// <summary>Gets a value indicating whether the stream is in a file of its own.</summary>
    public bool IsExternal { get; init; }

    /// <summary>Gets a value indicating whether a subtitle is for the deaf and hard of hearing.</summary>
    public bool IsHearingImpaired { get; init; }

    /// <summary>Gets a value indicating whether a subtitle stream is text (not a picture). Subtitle streams only.</summary>
    public bool? IsTextSubtitleStream { get; init; }

    /// <summary>Gets a value indicating whether the server can send a subtitle stream as a file of its own. Subtitle streams only.</summary>
    public bool? SupportsExternalStream { get; init; }

    /// <summary>
    /// Gets how a subtitle reaches the app for this playback: <c>External</c> (a file at <see cref="DeliveryUrl"/>),
    /// <c>Embed</c> (the app reads it inside the video), or <c>Encode</c> (burned into the video when chosen). Subtitle streams
    /// of a <c>PlaybackInfo</c> answer only.
    /// </summary>
    public string? DeliveryMethod { get; init; }

    /// <summary>Gets the URL of the subtitle file, relative to the server, for <c>External</c> delivery.</summary>
    public string? DeliveryUrl { get; init; }

    /// <summary>Gets a value indicating whether <see cref="DeliveryUrl"/> is on another server; never.</summary>
    public bool? IsExternalUrl { get; init; }
}
