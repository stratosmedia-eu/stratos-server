// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Images;
using Stratos.Sdk;

namespace Stratos.Core.Database.Rows;

/// <summary>The stored image of an item.</summary>
public sealed class ItemImageRow
{
    /// <summary>Gets the item the image belongs to.</summary>
    public Guid ItemId { get; init; }

    /// <summary>Gets the stored image role.</summary>
    public string Type { get; init; } = string.Empty;

    /// <summary>Gets the position within the role.</summary>
    public int Ordinal { get; init; }

    /// <summary>Gets the stored image source.</summary>
    public string Source { get; init; } = string.Empty;

    /// <summary>Gets the library root, if applicable.</summary>
    public Guid? RootId { get; init; }

    /// <summary>Gets the path or origin URL.</summary>
    public string Location { get; init; } = string.Empty;

    /// <summary>Gets the cache tag.</summary>
    public string Tag { get; init; } = string.Empty;

    /// <summary>Gets the BlurHash.</summary>
    public string BlurHash { get; init; } = string.Empty;

    /// <summary>Gets the width in pixels.</summary>
    public int Width { get; init; }

    /// <summary>Gets the height in pixels.</summary>
    public int Height { get; init; }

    /// <summary>Gets when the original was last changed.</summary>
    public DateTimeOffset ModifiedAt { get; init; }

    /// <summary>Maps a stored image for persistence.</summary>
    /// <param name="image">The item image to map.</param>
    /// <returns>The database row.</returns>
    public static ItemImageRow From(ItemImage image) => new()
    {
        ItemId = image.ItemId,
        Type = EnumText.ToText(image.Type),
        Ordinal = image.Position,
        Source = EnumText.ToText(image.Source),
        RootId = image.RootId,
        Location = image.Location,
        Tag = image.Tag,
        BlurHash = image.BlurHash,
        Width = image.Width,
        Height = image.Height,
        ModifiedAt = image.ModifiedAt,
    };

    /// <summary>Maps this row to the stored item image.</summary>
    /// <returns>The item image.</returns>
    public ItemImage ToImage() => new(
        ItemId, EnumText.Parse<ImageType>(Type), Ordinal, EnumText.Parse<ImageSource>(Source), RootId, Location, Tag, BlurHash, Width, Height, ModifiedAt);
}
