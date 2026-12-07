// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: immutable record, built from Stratos' trickplay layout, 2026-10-18.
// Derived from: jellyfin/MediaBrowser.Model/Dto/TrickplayInfoDto.cs @ 83d0d0e

namespace Stratos.Plugin.JellyfinCompat.Model;

/// <summary>The trickplay info of one resolution of an item, as Jellyfin 10.9 and later send it in <c>BaseItemDto.Trickplay</c>.</summary>
/// <param name="Width">The width of an individual thumbnail.</param>
/// <param name="Height">The height of an individual thumbnail.</param>
/// <param name="TileWidth">The number of thumbnails per row of a tile.</param>
/// <param name="TileHeight">The number of thumbnails per column of a tile.</param>
/// <param name="ThumbnailCount">The total number of thumbnails.</param>
/// <param name="Interval">The time between two thumbnails, in milliseconds.</param>
/// <param name="Bandwidth">The peak bandwidth of the tiles, in bits per second.</param>
internal sealed record TrickplayInfoDto(int Width, int Height, int TileWidth, int TileHeight, int ThumbnailCount, int Interval, int Bandwidth);
