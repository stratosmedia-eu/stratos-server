// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Items;

namespace Stratos.Core.Trickplay;

/// <summary>The picture format of a trickplay sheet.</summary>
public enum TrickplayImageFormat
{
    /// <summary>WebP, as the sheets are made (smaller).</summary>
    WebP,

    /// <summary>JPEG, converted from the WebP sheet on first request and kept; the Jellyfin apps expect it.</summary>
    Jpeg,
}

/// <summary>A sheet file ready to send.</summary>
/// <param name="Path">The file.</param>
/// <param name="ContentType">The media type.</param>
/// <param name="ETag">The entity tag (quoted); changes when the sheets are made again.</param>
/// <param name="Length">The size in bytes.</param>
public sealed record TrickplaySheetFile(string Path, string ContentType, string ETag, long Length);

/// <summary>
/// Reads the trickplay sprites that the <c>trickplay.generate</c> job made (TRK-02), for the REST API and the
/// Jellyfin-compatible routes (TRK-03). It does not check who may see the item: the caller does (D-13).
/// </summary>
public interface ITrickplayReader
{
    /// <summary>Gets the layout of an item's sprites.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The layout, or <c>null</c> when the item has no sprites (yet).</returns>
    Task<TrickplayDto?> GetAsync(Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>Gets one sheet.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="index">The sheet, from 0.</param>
    /// <param name="format">The picture format.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The file, or <c>null</c> when there is no such sheet.</returns>
    Task<TrickplaySheetFile?> GetSheetAsync(Guid itemId, int index, TrickplayImageFormat format, CancellationToken cancellationToken = default);
}
