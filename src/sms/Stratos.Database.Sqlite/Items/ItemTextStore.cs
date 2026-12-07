// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Items.Texts;
using System.Globalization;
using System.Text.Json;

namespace Stratos.Database.Sqlite.Items;

/// <summary>The Sqlite implementation of <see cref="IItemTextStore"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class ItemTextStore(IDbConnectionFactory db) : IItemTextStore
{
    /// <inheritdoc/>
    public async Task<ItemTexts?> GetAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            "SELECT overview AS Overview, tagline AS Tagline, original_title AS OriginalTitle, community_rating AS CommunityRating, source AS Source, fetched_at AS FetchedAt FROM media_item_texts WHERE media_item_id = @ItemId",
            new { ItemId = itemId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var genres = await connection.QueryAsync<string>(new CommandDefinition(
            "SELECT name FROM media_item_genres WHERE media_item_id = @ItemId ORDER BY position",
            new { ItemId = itemId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return new ItemTexts(itemId, row.Overview, row.Tagline, row.OriginalTitle, row.CommunityRating, [.. genres], row.Source, row.FetchedAt);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<Guid, ItemTexts>> ListAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        if (itemIds.Count == 0)
        {
            return new Dictionary<Guid, ItemTexts>();
        }

        var ids = JsonSerializer.Serialize(itemIds.Select(id => id.ToString("D", CultureInfo.InvariantCulture)).Distinct(StringComparer.Ordinal));
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = (await connection.QueryAsync<ListRow>(new CommandDefinition(
            "SELECT media_item_id AS ItemId, overview AS Overview, tagline AS Tagline, original_title AS OriginalTitle, community_rating AS CommunityRating, source AS Source, fetched_at AS FetchedAt FROM media_item_texts WHERE media_item_id IN (SELECT value FROM json_each(@Ids))",
            new { Ids = ids },
            cancellationToken: cancellationToken)).ConfigureAwait(false)).ToArray();
        if (rows.Length == 0)
        {
            return new Dictionary<Guid, ItemTexts>();
        }

        var genres = (await connection.QueryAsync<GenreRow>(new CommandDefinition(
            "SELECT media_item_id AS ItemId, name AS Name FROM media_item_genres WHERE media_item_id IN (SELECT value FROM json_each(@Ids)) ORDER BY media_item_id, position",
            new { Ids = ids },
            cancellationToken: cancellationToken)).ConfigureAwait(false)).GroupBy(row => row.ItemId).ToDictionary(group => group.Key, group => group.Select(row => row.Name).ToArray());
        return rows.ToDictionary(
            row => row.ItemId,
            row => new ItemTexts(row.ItemId, row.Overview, row.Tagline, row.OriginalTitle, row.CommunityRating, genres.GetValueOrDefault(row.ItemId) ?? [], row.Source, row.FetchedAt));
    }

    /// <inheritdoc/>
    public async Task SetAsync(ItemTexts texts, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(texts);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var key = new { ItemId = texts.ItemId };
        await connection.ExecuteAsync(new CommandDefinition("DELETE FROM media_item_texts WHERE media_item_id = @ItemId", key, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition("DELETE FROM media_item_genres WHERE media_item_id = @ItemId", key, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO media_item_texts (media_item_id, overview, tagline, original_title, community_rating, source, fetched_at) VALUES (@ItemId, @Overview, @Tagline, @OriginalTitle, @CommunityRating, @Source, @FetchedAt)",
            new { texts.ItemId, texts.Overview, texts.Tagline, texts.OriginalTitle, texts.CommunityRating, texts.Source, texts.FetchedAt },
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (texts.Genres.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "INSERT INTO media_item_genres (media_item_id, position, name) VALUES (@ItemId, @Position, @Name)",
                texts.Genres.Select((name, position) => new { texts.ItemId, Position = position, Name = name }).ToArray(),
                transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private sealed class ListRow
    {
        public Guid ItemId { get; set; }

        public string? Overview { get; set; }

        public string? Tagline { get; set; }

        public string? OriginalTitle { get; set; }

        public double? CommunityRating { get; set; }

        public string Source { get; set; } = string.Empty;

        public DateTimeOffset FetchedAt { get; set; }
    }

    private sealed class GenreRow
    {
        public Guid ItemId { get; set; }

        public string Name { get; set; } = string.Empty;
    }

    private sealed class Row
    {
        public string? Overview { get; set; }

        public string? Tagline { get; set; }

        public string? OriginalTitle { get; set; }

        public double? CommunityRating { get; set; }

        public string Source { get; set; } = string.Empty;

        public DateTimeOffset FetchedAt { get; set; }
    }
}
