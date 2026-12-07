// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Collections;
using Stratos.Core.Database;
using Stratos.Core.Items.Images;
using Stratos.Sdk;

namespace Stratos.Database.Sqlite.Collections;

/// <summary>The Sqlite implementation of <see cref="ICollectionAutomationStore"/> (COLL-02).</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class CollectionAutomationStore(IDbConnectionFactory db) : ICollectionAutomationStore
{
    private const string ImageColumns = "collection_id, type, ordinal, source, location, tag, blur_hash, width, height, modified_at";

    /// <inheritdoc/>
    public async Task<LibraryCollectionSettings?> GetSettingsAsync(Guid libraryId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<SettingsRow>(new CommandDefinition(
            "SELECT collections_automatic AS Automatic, collections_min_titles AS MinTitles, collections_collapse AS Collapse FROM libraries WHERE id = @LibraryId",
            new { LibraryId = libraryId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row is null ? null : new LibraryCollectionSettings(row.Automatic, row.MinTitles, row.Collapse);
    }

    /// <inheritdoc/>
    public async Task<bool> SetSettingsAsync(Guid libraryId, LibraryCollectionSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var changed = await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE libraries SET collections_automatic = @Automatic, collections_min_titles = @MinTitles, collections_collapse = @Collapse WHERE id = @LibraryId",
            new { LibraryId = libraryId, settings.Automatic, settings.MinTitles, settings.Collapse },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return changed > 0;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<CollectionGroup>> ListExternalIdGroupsAsync(Guid libraryId, string provider, CancellationToken cancellationToken = default)
    {
        // The key goes into a JSON path or a parameter, never into the text: only letters, digits and underscores are accepted.
        if (string.IsNullOrEmpty(provider) || !provider.All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
        {
            throw new ArgumentException("The provider key is letters, digits and underscores.", nameof(provider));
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<GroupRow>(new CommandDefinition(
            "SELECT id AS ItemId, json_extract(external_ids, @Path) AS Key FROM media_items WHERE library_id = @LibraryId AND json_extract(external_ids, @Path) IS NOT NULL ORDER BY Key, id",
            new { LibraryId = libraryId, Path = "$.\"" + provider + "\"" },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.GroupBy(row => row.Key, StringComparer.Ordinal).Select(group => new CollectionGroup(group.Key, [.. group.Select(row => row.ItemId)]))];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ItemImage>> ListImagesAsync(Guid collectionId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<ImageRow>(new CommandDefinition(
            $"SELECT {ImageColumns} FROM collection_images WHERE collection_id = @CollectionId ORDER BY type, ordinal",
            new { CollectionId = collectionId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => row.ToImage())];
    }

    /// <inheritdoc/>
    public async Task ReplaceImagesAsync(Guid collectionId, IReadOnlyList<ItemImage> images, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(images);
        if (images.Any(image => image.ItemId != collectionId))
        {
            throw new ArgumentException("Every image must belong to the collection.", nameof(images));
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM collection_images WHERE collection_id = @CollectionId", new { CollectionId = collectionId }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (images.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                $"INSERT INTO collection_images ({ImageColumns}) VALUES (@CollectionId, @Type, @Ordinal, @Source, @Location, @Tag, @BlurHash, @Width, @Height, @ModifiedAt)",
                images.Select(ImageRow.From).ToArray(),
                transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private sealed class SettingsRow
    {
        public bool Automatic { get; init; }

        public int MinTitles { get; init; }

        public bool Collapse { get; init; }
    }

    private sealed class GroupRow
    {
        public Guid ItemId { get; init; }

        public string Key { get; init; } = string.Empty;
    }

    private sealed class ImageRow
    {
        public Guid CollectionId { get; init; }

        public string Type { get; init; } = string.Empty;

        public int Ordinal { get; init; }

        public string Source { get; init; } = string.Empty;

        public string Location { get; init; } = string.Empty;

        public string Tag { get; init; } = string.Empty;

        public string BlurHash { get; init; } = string.Empty;

        public int Width { get; init; }

        public int Height { get; init; }

        public DateTimeOffset ModifiedAt { get; init; }

        // The table's source column says "remote" (an outside service) or "uploaded" (a person's picture, COLL-05).
        public static ImageRow From(ItemImage image) => new()
        {
            CollectionId = image.ItemId,
            Type = EnumText.ToText(image.Type),
            Ordinal = image.Position,
            Source = image.Source == ImageSource.Remote ? "remote" : "uploaded",
            Location = image.Location,
            Tag = image.Tag,
            BlurHash = image.BlurHash,
            Width = image.Width,
            Height = image.Height,
            ModifiedAt = image.ModifiedAt,
        };

        public ItemImage ToImage() => new(
            CollectionId,
            EnumText.Parse<ImageType>(Type),
            Ordinal,
            Source == "remote" ? ImageSource.Remote : ImageSource.Uploaded,
            null,
            Location,
            Tag,
            BlurHash,
            Width,
            Height,
            ModifiedAt);
    }
}
