// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Photos.Reading;

/// <summary>What a photo's EXIF says about it. Everything may be missing.</summary>
public sealed record PhotoMetadata
{
    /// <summary>Gets metadata that knows nothing.</summary>
    public static PhotoMetadata Empty { get; } = new();

    /// <summary>
    /// Gets when it was taken (<c>DateTimeOriginal</c>, else <c>DateTime</c>), in UTC when the file gives the offset;
    /// otherwise the camera's local time read as UTC (<see cref="TakenAtHasOffset"/> is then <c>false</c>).
    /// </summary>
    public DateTimeOffset? TakenAt { get; init; }

    /// <summary>Gets whether <see cref="TakenAt"/> came with its UTC offset (<c>OffsetTimeOriginal</c>).</summary>
    public bool TakenAtHasOffset { get; init; }

    /// <summary>Gets the camera's maker, or <c>null</c>.</summary>
    public string? Make { get; init; }

    /// <summary>Gets the camera's model, or <c>null</c>.</summary>
    public string? Model { get; init; }

    /// <summary>Gets the EXIF orientation (1–8), or <c>null</c>.</summary>
    public int? Orientation { get; init; }

    /// <summary>Gets the width in pixels, or <c>null</c>.</summary>
    public int? Width { get; init; }

    /// <summary>Gets the height in pixels, or <c>null</c>.</summary>
    public int? Height { get; init; }

    /// <summary>Gets the latitude in degrees (north positive), or <c>null</c>.</summary>
    public double? Latitude { get; init; }

    /// <summary>Gets the longitude in degrees (east positive), or <c>null</c>.</summary>
    public double? Longitude { get; init; }
}
