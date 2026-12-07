// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Music;

namespace Stratos.Plugin.Music.Model;

/// <summary>One artist of a track in one role.</summary>
/// <param name="ArtistId">The stored artist (<see cref="MusicArtist.Id"/>).</param>
/// <param name="Role">What the artist did on the track.</param>
public sealed record TrackArtist(Guid ArtistId, ArtistRole Role);
