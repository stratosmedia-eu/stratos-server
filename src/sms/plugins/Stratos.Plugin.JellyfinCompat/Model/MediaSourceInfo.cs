// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, no path, the fields the browsing and playing clients read, 2026-10-16; transcoding fields, 2026-10-17.
// Derived from: jellyfin/MediaBrowser.Model/Dto/MediaSourceInfo.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>One playable file of an item. The path of the file is never sent.</summary>
/// <param name="Id">The id of the source; Stratos uses the item's id.</param>
/// <param name="Name">The name a client shows.</param>
/// <param name="MediaStreams">The streams of the file.</param>
internal sealed record MediaSourceInfo(string Id, string Name, IReadOnlyList<MediaStream> MediaStreams)
{
    /// <summary>Gets how the file is reached; always "File".</summary>
    public string Protocol { get; init; } = "File";

    /// <summary>Gets the kind of source; always "Default".</summary>
    public string Type { get; init; } = "Default";

    /// <summary>Gets the container (the file extension).</summary>
    public string? Container { get; init; }

    /// <summary>Gets the size in bytes.</summary>
    public long? Size { get; init; }

    /// <summary>Gets the duration in ticks.</summary>
    public long? RunTimeTicks { get; init; }

    /// <summary>Gets a value indicating whether the source is on another server; never.</summary>
    public bool IsRemote { get; init; }

    /// <summary>Gets a value indicating whether the client may play the file as it is.</summary>
    public bool SupportsDirectPlay { get; init; } = true;

    /// <summary>Gets a value indicating whether the client may be sent the file's streams repackaged.</summary>
    public bool SupportsDirectStream { get; init; } = true;

    /// <summary>Gets a value indicating whether the server may transcode the file; not yet (STR-03, JFC-04b).</summary>
    public bool SupportsTranscoding { get; init; }

    /// <summary>Gets the overall bitrate of the file in bits per second, from its size and duration.</summary>
    public int? Bitrate { get; init; }

    /// <summary>
    /// Gets the URL that plays the file as it is, relative to the server, with the app's token. Not a property of
    /// Jellyfin's model (Emby's apps read it); Jellyfin's apps build the same URL themselves and ignore it. Set only in
    /// the answer to <c>PlaybackInfo</c>.
    /// </summary>
    public string? DirectStreamUrl { get; init; }

    /// <summary>Gets a value indicating whether the stream has no end (live TV); never.</summary>
    public bool IsInfiniteStream { get; init; }

    /// <summary>Gets a value indicating whether the source must be opened first (live TV); never.</summary>
    public bool RequiresOpening { get; init; }

    /// <summary>Gets a value indicating whether the source must be closed after use; never.</summary>
    public bool RequiresClosing { get; init; }

    /// <summary>Gets a value indicating whether the source loops; never.</summary>
    public bool RequiresLooping { get; init; }

    /// <summary>Gets a value indicating whether the source may be probed; always.</summary>
    public bool SupportsProbing { get; init; } = true;

    /// <summary>Gets a value indicating whether the source is read at its native frame rate; never.</summary>
    public bool ReadAtNativeFramerate { get; init; }

    /// <summary>Gets a value indicating whether FFmpeg ignores timestamps; never.</summary>
    public bool IgnoreDts { get; init; }

    /// <summary>Gets a value indicating whether FFmpeg ignores the index; never.</summary>
    public bool IgnoreIndex { get; init; }

    /// <summary>Gets a value indicating whether FFmpeg generates timestamps; never.</summary>
    public bool GenPtsInput { get; init; }

    /// <summary>Gets a value indicating whether the most compatible transcoding profile is forced; never.</summary>
    public bool UseMostCompatibleTranscodingProfile { get; init; }

    /// <summary>Gets a value indicating whether the item has media segments (intro, credits); not yet.</summary>
    public bool HasSegments { get; init; }

    /// <summary>Gets the protocol of <see cref="TranscodingUrl"/>: <c>hls</c> for Stratos' sessions, Jellyfin's default <c>http</c> otherwise.</summary>
    public string TranscodingSubProtocol { get; init; } = "http";

    /// <summary>Gets the URL (from the server root) of the remux or transcode the app plays when it cannot play the file; omitted otherwise.</summary>
    public string? TranscodingUrl { get; init; }

    /// <summary>Gets the container of the transcode's segments (<c>mp4</c>: fragmented MP4); omitted without a transcode.</summary>
    public string? TranscodingContainer { get; init; }

    /// <summary>Gets why the file is not played as it is, as Jellyfin's <c>TranscodeReason</c> names; omitted for direct play.</summary>
    public IReadOnlyList<string>? TranscodeReasons { get; init; }

    /// <summary>Gets how the default audio stream was chosen; Jellyfin's default.</summary>
    public string DefaultAudioIndexSource { get; init; } = "None";

    /// <summary>Gets the HTTP headers a client must send; none.</summary>
    public IReadOnlyDictionary<string, string> RequiredHttpHeaders { get; init; } = new Dictionary<string, string>();

    /// <summary>Gets the attachments of the file (fonts); none yet.</summary>
    public IReadOnlyList<object> MediaAttachments { get; init; } = [];

    /// <summary>Gets the formats of the file; none.</summary>
    public IReadOnlyList<string> Formats { get; init; } = [];

    /// <summary>Gets the index of the audio stream a client plays first.</summary>
    public int? DefaultAudioStreamIndex { get; init; }

    /// <summary>Gets the index of the subtitle stream chosen for this playback, or <c>null</c> for none.</summary>
    public int? DefaultSubtitleStreamIndex { get; init; }
}
