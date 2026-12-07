// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Items;

/// <summary>
/// The scrub-preview sprites of a video (TRK-03): thumbnails taken at a fixed interval, laid out in sheets. Thumbnail <c>n</c>
/// (the picture at <c>n × IntervalMs</c>) is on sheet <c>n / (Columns × Rows)</c>, in column <c>n % Columns</c> of row
/// <c>(n / Columns) % Rows</c>. A sheet is fetched from <c>/api/v1/items/{id}/trickplay/{index}.webp</c> (or <c>.jpg</c>);
/// pass <see cref="Tag"/> as <c>?tag=</c> to allow a year of caching.
/// </summary>
/// <param name="IntervalMs">The time between two thumbnails, in milliseconds.</param>
/// <param name="ThumbnailWidth">The width of one thumbnail, in pixels.</param>
/// <param name="ThumbnailHeight">The height of one thumbnail, in pixels.</param>
/// <param name="Columns">How many thumbnails a sheet holds across.</param>
/// <param name="Rows">How many thumbnails a sheet holds down.</param>
/// <param name="ThumbnailCount">How many thumbnails the video has in all.</param>
/// <param name="SheetCount">How many sheets there are.</param>
/// <param name="Tag">Changes whenever the sheets are made again; use it as the <c>tag</c> query value.</param>
public sealed record TrickplayDto(
    long IntervalMs,
    int ThumbnailWidth,
    int ThumbnailHeight,
    int Columns,
    int Rows,
    int ThumbnailCount,
    int SheetCount,
    string Tag);
