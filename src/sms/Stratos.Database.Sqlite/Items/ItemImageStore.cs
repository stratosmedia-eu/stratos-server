// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Items.Images;
using Stratos.Sdk;
using System.Globalization;
using System.Text.Json;

namespace Stratos.Database.Sqlite.Items;

/// <summary>The Sqlite implementation of <see cref="IItemImageStore"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class ItemImageStore(IDbConnectionFactory db) : IItemImageStore
{
    private const string Columns = "media_item_id, type, ordinal, source, root_id, location, tag, blur_hash, width, height, modified_at";

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ItemImage>> ListAsync(Guid itemId, CancellationToken cancellationToken = default) =>
        await ListAsync([itemId], cancellationToken).ConfigureAwait(false);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ItemImage>> ListAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        if (itemIds.Count == 0)
        {
            return [];
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<ImageRow>(new CommandDefinition(
            $"SELECT media_item_id AS item_id, type, ordinal, source, root_id, location, tag, blur_hash, width, height, modified_at FROM media_item_images WHERE media_item_id IN (SELECT value FROM json_each(@Ids)) ORDER BY media_item_id, type, ordinal",
            new { Ids = JsonSerializer.Serialize(itemIds.Select(id => id.ToString("D", CultureInfo.InvariantCulture)).Distinct(StringComparer.Ordinal)) },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => row.ToImage())];
    }

    /// <inheritdoc/>
    public async Task ReplaceAsync(Guid itemId, IReadOnlyList<ItemImage> images, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(images);
        if (images.Any(image => image.ItemId != itemId))
        {
            throw new ArgumentException("Every image must belong to the item.", nameof(images));
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM media_item_images WHERE media_item_id = @ItemId", new { ItemId = itemId }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (images.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                $"INSERT INTO media_item_images ({Columns}) VALUES (@ItemId, @Type, @Ordinal, @Source, @RootId, @Location, @Tag, @BlurHash, @Width, @Height, @ModifiedAt)",
                images.Select(ImageRow.From).ToArray(),
                transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private sealed class ImageRow
    {
        public Guid ItemId { get; init; }

        public string Type { get; init; } = string.Empty;

        public int Ordinal { get; init; }

        public string Source { get; init; } = string.Empty;

        public Guid? RootId { get; init; }

        public string Location { get; init; } = string.Empty;

        public string Tag { get; init; } = string.Empty;

        public string BlurHash { get; init; } = string.Empty;

        public int Width { get; init; }

        public int Height { get; init; }

        public DateTimeOffset ModifiedAt { get; init; }

        public static ImageRow From(ItemImage image) => new()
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

        public ItemImage ToImage() => new(
            ItemId, EnumText.Parse<ImageType>(Type), Ordinal, EnumText.Parse<ImageSource>(Source), RootId, Location, Tag, BlurHash, Width, Height, ModifiedAt);
    }
}
