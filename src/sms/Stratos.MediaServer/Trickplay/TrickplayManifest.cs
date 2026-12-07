// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Trickplay;

/// <summary>
/// Describes the trickplay sprites of one item (TRK-02): written next to the sheets as <c>manifest.json</c>, and the proof
/// that they belong to the current file.
/// </summary>
/// <param name="Fingerprint">Identifies the file and the settings the sheets were made from; a different value means they are stale.</param>
/// <param name="IntervalMs">The time between two thumbnails.</param>
/// <param name="ThumbnailWidth">The width of one thumbnail in pixels.</param>
/// <param name="ThumbnailHeight">The height of one thumbnail in pixels.</param>
/// <param name="Columns">How many thumbnails a sheet holds across.</param>
/// <param name="Rows">How many thumbnails a sheet holds down.</param>
/// <param name="ThumbnailCount">How many thumbnails the item has.</param>
/// <param name="SheetCount">How many sheet files there are (<c>sheet-0.webp</c> …).</param>
public sealed record TrickplayManifest(
    string Fingerprint,
    int IntervalMs,
    int ThumbnailWidth,
    int ThumbnailHeight,
    int Columns,
    int Rows,
    int ThumbnailCount,
    int SheetCount)
{
    /// <summary>The name of the manifest file in an item's folder.</summary>
    public const string FileName = "manifest.json";

    /// <summary>The time between two thumbnails, in milliseconds (TRK-02.1).</summary>
    public const int DefaultIntervalMs = 10_000;

    /// <summary>The width of a thumbnail, in pixels (TRK-02.1).</summary>
    public const int DefaultThumbnailWidth = 320;

    /// <summary>The number of thumbnails across a sheet.</summary>
    public const int DefaultColumns = 10;

    /// <summary>The number of thumbnails down a sheet.</summary>
    public const int DefaultRows = 10;
}
