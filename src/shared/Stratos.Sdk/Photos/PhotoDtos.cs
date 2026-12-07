// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Items;

namespace Stratos.Sdk.Photos;

/// <summary>One photo or video in the photo timeline (PHOTO-01).</summary>
/// <param name="Id">The item's ID.</param>
/// <param name="LibraryId">The photo library.</param>
/// <param name="Title">The title (the file name, without extension).</param>
/// <param name="IsVideo"><c>true</c> for a video taken with a camera or phone.</param>
/// <param name="AlbumId">The album (the folder) it is in, or <c>null</c> for a file in the library's root.</param>
/// <param name="TakenAt">When it was taken, in UTC (from the file's metadata, else the file's time), or <c>null</c>.</param>
/// <remarks>
/// The place a photo was taken is stored but not returned: coordinates tell where a household lives, and who may see
/// them is a decision of its own (PHOTO, later).
/// </remarks>
public sealed record PhotoDto(Guid Id, Guid LibraryId, string Title, bool IsVideo, Guid? AlbumId = null, DateTimeOffset? TakenAt = null)
{
    /// <summary>Gets the width in pixels, or <c>null</c>.</summary>
    public int? Width { get; init; }

    /// <summary>Gets the height in pixels, or <c>null</c>.</summary>
    public int? Height { get; init; }

    /// <summary>Gets the camera's maker, or <c>null</c>.</summary>
    public string? CameraMake { get; init; }

    /// <summary>Gets the camera's model, or <c>null</c>.</summary>
    public string? CameraModel { get; init; }

    /// <summary>Gets whether the file says where it was taken (the place itself is not returned).</summary>
    public bool HasLocation { get; init; }

    /// <summary>Gets the images (the thumbnail, from the image store), in the shape of the item endpoints.</summary>
    public IReadOnlyList<ImageInfoDto> Images { get; init => field = value ?? []; } = [];
}

/// <summary>A photo album: the photos of one folder (PHOTO-01).</summary>
/// <param name="Id">The album's item ID.</param>
/// <param name="LibraryId">The photo library.</param>
/// <param name="Title">The album's name (the folder's).</param>
/// <param name="PhotoCount">How many photos and videos it holds.</param>
/// <param name="FirstTakenAt">When its earliest photo was taken, or <c>null</c>.</param>
/// <param name="LastTakenAt">When its latest photo was taken, or <c>null</c>.</param>
public sealed record PhotoAlbumDto(Guid Id, Guid LibraryId, string Title, int PhotoCount, DateTimeOffset? FirstTakenAt = null, DateTimeOffset? LastTakenAt = null);
