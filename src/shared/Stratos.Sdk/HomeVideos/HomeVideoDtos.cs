// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.HomeVideos;

/// <summary>One home video in its folder (HOMEVID).</summary>
/// <param name="Id">The item's ID; it plays through the item routes.</param>
/// <param name="Title">The title (the file name, without extension).</param>
/// <param name="TakenAt">When it was recorded, as far as the server knows: the file's time, in UTC; <c>null</c> before the first scan stored it.</param>
/// <param name="DurationMs">How long it runs, in milliseconds, once probed; <c>null</c> before.</param>
public sealed record HomeVideoDto(Guid Id, string Title, DateTimeOffset? TakenAt = null, long? DurationMs = null);

/// <summary>A folder of home videos (an event, a trip), with its videos by date (HOMEVID).</summary>
/// <param name="LibraryId">The home-video library.</param>
/// <param name="Videos">The videos, oldest first.</param>
/// <param name="FolderId">The folder's item ID, or <c>null</c> for the videos in the library's root.</param>
/// <param name="Title">The folder's name, or <c>null</c> for the root.</param>
public sealed record HomeVideoFolderDto(Guid LibraryId, IReadOnlyList<HomeVideoDto> Videos, Guid? FolderId = null, string? Title = null);
