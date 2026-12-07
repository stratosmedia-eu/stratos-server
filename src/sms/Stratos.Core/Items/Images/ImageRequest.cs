// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Items.Images;

/// <summary>
/// The size a client wants. Without any value the original is served unchanged. All sizes are in pixels.
/// </summary>
/// <remarks>
/// <c>MaxWidth</c>/<c>MaxHeight</c> fit the image inside the box, keeping its proportions. <c>FillWidth</c>/<c>FillHeight</c>
/// cover the box (and cut what sticks out). A picture is never enlarged beyond its original size.
/// </remarks>
public sealed record ImageRequest
{
    /// <summary>The largest side length a request may ask for.</summary>
    public const int MaxSide = 4096;

    /// <summary>Gets the width of the box to fit into.</summary>
    public int? MaxWidth { get; init; }

    /// <summary>Gets the height of the box to fit into.</summary>
    public int? MaxHeight { get; init; }

    /// <summary>Gets the width of the box to cover.</summary>
    public int? FillWidth { get; init; }

    /// <summary>Gets the height of the box to cover.</summary>
    public int? FillHeight { get; init; }

    /// <summary>Gets the encoder quality, 1 to 100; <c>null</c> for the default (85).</summary>
    public int? Quality { get; init; }

    /// <summary>Gets a value indicating whether the original is wanted unchanged.</summary>
    public bool IsOriginal => MaxWidth is null && MaxHeight is null && FillWidth is null && FillHeight is null;

    /// <summary>Gets the request with every value brought into range (1 to <see cref="MaxSide"/>; quality 1 to 100).</summary>
    /// <returns>The clamped request; a value that is zero or negative counts as not given.</returns>
    public ImageRequest Normalize() => new()
    {
        MaxWidth = Side(MaxWidth),
        MaxHeight = Side(MaxHeight),
        FillWidth = Side(FillWidth),
        FillHeight = Side(FillHeight),
        Quality = Quality is > 0 ? Math.Min(Quality.Value, 100) : null,
    };

    private static int? Side(int? value) => value is > 0 ? Math.Min(value.Value, MaxSide) : null;
}
