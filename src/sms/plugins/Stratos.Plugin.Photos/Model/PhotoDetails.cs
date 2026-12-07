// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Photos.Model;

/// <summary>What only a photo has, beside its item (<c>media_items</c>, kind <c>photo</c>, child of its album).</summary>
/// <param name="PhotoId">The photo's item.</param>
/// <param name="LibraryId">Its library.</param>
/// <param name="IsVideo"><c>true</c> for a video taken with a camera or phone.</param>
public sealed record PhotoDetails(Guid PhotoId, Guid LibraryId, bool IsVideo)
{
    /// <summary>Gets when it was taken, in UTC, or <c>null</c>.</summary>
    public DateTimeOffset? TakenAt { get; init; }

    /// <summary>Gets where <see cref="TakenAt"/> came from: <c>exif</c> with its offset, <c>exifLocal</c> without, or <c>file</c> (the file's time).</summary>
    public string? TakenAtSource { get; init; }

    /// <summary>Gets the camera's maker, or <c>null</c>.</summary>
    public string? CameraMake { get; init; }

    /// <summary>Gets the camera's model, or <c>null</c>.</summary>
    public string? CameraModel { get; init; }

    /// <summary>Gets the EXIF orientation (1–8), or <c>null</c>.</summary>
    public int? Orientation { get; init; }

    /// <summary>Gets the width in pixels, or <c>null</c>.</summary>
    public int? Width { get; init; }

    /// <summary>Gets the height in pixels, or <c>null</c>.</summary>
    public int? Height { get; init; }

    /// <summary>Gets the latitude in degrees, or <c>null</c>. Stored, never returned by the API yet.</summary>
    public double? Latitude { get; init; }

    /// <summary>Gets the longitude in degrees, or <c>null</c>. Stored, never returned by the API yet.</summary>
    public double? Longitude { get; init; }
}
