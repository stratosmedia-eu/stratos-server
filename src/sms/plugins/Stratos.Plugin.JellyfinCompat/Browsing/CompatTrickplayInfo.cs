// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Microsoft.AspNetCore.Http;
using Stratos.Core.Trickplay;
using Stratos.Plugin.JellyfinCompat.Model;

namespace Stratos.Plugin.JellyfinCompat.Browsing;

/// <summary>Maps the native sprite layout to the width map and the item field used by Jellyfin clients.</summary>
internal static class CompatTrickplayInfo
{
    private static readonly IReadOnlyDictionary<int, TrickplayInfoDto> _noWidths = new Dictionary<int, TrickplayInfoDto>();
    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<int, TrickplayInfoDto>> _noSources =
        new Dictionary<string, IReadOnlyDictionary<int, TrickplayInfoDto>>();

    /// <summary>Gets the <c>Trickplay</c> field of an item: media source id → width → info.</summary>
    /// <param name="itemId">The item (also its only media source).</param>
    /// <param name="reader">Reads the sprites.</param>
    /// <param name="includeEmpty">Whether an explicitly requested field is returned empty when the video has no sprites.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The field, or <c>null</c> when the item has no sprites and an empty field was not requested.</returns>
    public static async Task<IReadOnlyDictionary<string, IReadOnlyDictionary<int, TrickplayInfoDto>>?> ForItemAsync(
        Guid itemId, ITrickplayReader reader, bool includeEmpty, CancellationToken cancellationToken)
    {
        var widths = await ByWidthAsync(itemId, reader, cancellationToken);
        if (widths.Count == 0)
        {
            return includeEmpty ? _noSources : null;
        }

        return new Dictionary<string, IReadOnlyDictionary<int, TrickplayInfoDto>>
        {
            [itemId.ToString("N", CultureInfo.InvariantCulture)] = widths,
        };
    }

    /// <summary>Reads the requested field for each visible video in an already filtered list.</summary>
    /// <param name="items">The mapped items of the list.</param>
    /// <param name="query">The request fields.</param>
    /// <param name="reader">Reads the sprites.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    public static async Task AddRequestedInfoAsync(IList<BaseItemDto> items, IQueryCollection query, ITrickplayReader reader, CancellationToken cancellationToken)
    {
        if (!WantsField(query))
        {
            return;
        }

        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            if (item.MediaType == "Video")
            {
                items[index] = item with { Trickplay = await ForItemAsync(item.Id, reader, includeEmpty: true, cancellationToken) };
            }
        }
    }

    /// <summary>Checks whether the client explicitly requested the <c>Trickplay</c> field.</summary>
    /// <param name="query">The query parameters.</param>
    /// <returns>Whether the field is requested.</returns>
    internal static bool WantsField(IQueryCollection query) =>
        BrowseRequest.List(query, "Fields").Contains("Trickplay", StringComparer.OrdinalIgnoreCase);

    /// <summary>Reads the available width map of an item whose visibility has already been checked.</summary>
    /// <param name="itemId">The visible item.</param>
    /// <param name="reader">Reads the sprite layout and sheets.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The widths and their matching layout data, or an empty map.</returns>
    internal static async Task<IReadOnlyDictionary<int, TrickplayInfoDto>> ByWidthAsync(
        Guid itemId, ITrickplayReader reader, CancellationToken cancellationToken)
    {
        if (await reader.GetAsync(itemId, cancellationToken) is not { } layout)
        {
            return _noWidths;
        }

        var bandwidth = 0;
        if (await reader.GetSheetAsync(itemId, 0, TrickplayImageFormat.Jpeg, cancellationToken) is { } first)
        {
            var seconds = layout.IntervalMs / 1000d * layout.Columns * layout.Rows;
            bandwidth = (int)Math.Min(int.MaxValue, first.Length * 8 / Math.Max(1d, seconds));
        }

        var info = new TrickplayInfoDto(layout.ThumbnailWidth, layout.ThumbnailHeight, layout.Columns, layout.Rows, layout.ThumbnailCount, (int)layout.IntervalMs, bandwidth);
        return new Dictionary<int, TrickplayInfoDto> { [layout.ThumbnailWidth] = info };
    }
}
