// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, no error code until a decision can refuse (JFC-04b), 2026-10-16.
// Derived from: jellyfin/MediaBrowser.Model/MediaInfo/PlaybackInfoResponse.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>The answer to <c>/Items/{id}/PlaybackInfo</c>: how an item can be played.</summary>
/// <param name="MediaSources">The playable files of the item; Stratos has one per item.</param>
/// <param name="PlaySessionId">
/// The id the app sends back with its playback reports (<c>/Sessions/Playing*</c>) and the transcode routes; the Stratos
/// session's id when the server converts the file.
/// </param>
/// <param name="ErrorCode">
/// Jellyfin's <c>PlaybackErrorCode</c> when the item cannot be played on this app at all (<c>NoCompatibleStream</c>);
/// omitted otherwise.
/// </param>
internal sealed record PlaybackInfoResponse(IReadOnlyList<MediaSourceInfo> MediaSources, string PlaySessionId, string? ErrorCode = null);
