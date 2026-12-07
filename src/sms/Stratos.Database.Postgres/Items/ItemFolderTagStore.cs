// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Items.Tags;

namespace Stratos.Database.Postgres.Items;

/// <summary>The SQLite implementation of <see cref="IItemFolderTagStore"/> (migration 0054).</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class ItemFolderTagStore(IDbConnectionFactory db) : IItemFolderTagStore
{
    // A container's tags are the union of its children's, so the rows are made bottom-up: three passes cover
    // artist → album → track and series → season → episode, and a pass that has nothing new inserts nothing.
    private const int ContainerLevels = 3;

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> ListKeysByRootAsync(Guid rootId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<KeyRow>(new CommandDefinition(
            "SELECT t.item_id, t.tag_key FROM item_folder_tags AS t JOIN media_items AS i ON i.id = t.item_id WHERE i.root_id = @RootId",
            new { RootId = rootId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return rows.GroupBy(row => row.ItemId).ToDictionary(group => group.Key, group => (IReadOnlyList<string>)[.. group.Select(row => row.TagKey)]);
    }

    /// <inheritdoc/>
    public async Task ReplaceAsync(Guid itemId, IReadOnlyList<FolderTag> tags, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tags);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition("DELETE FROM item_folder_tags WHERE item_id = @ItemId", new { ItemId = itemId }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (tags.Count > 0)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "INSERT INTO item_folder_tags (item_id, tag_key, tag, source) VALUES (@ItemId, @Key, @Name, 'folder')",
                tags.Select(tag => new { ItemId = itemId, tag.Key, tag.Name }),
                transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task RebuildContainersAsync(Guid libraryId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var parameters = new { LibraryId = libraryId };
        await connection.ExecuteAsync(new CommandDefinition(
            """
            DELETE FROM item_folder_tags
            WHERE item_id IN (SELECT id FROM media_items AS p WHERE p.library_id = @LibraryId AND EXISTS (SELECT 1 FROM media_items AS c WHERE c.parent_id = p.id))
            """,
            parameters,
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        for (var level = 0; level < ContainerLevels; level++)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO item_folder_tags (item_id, tag_key, tag, source)
                SELECT c.parent_id, t.tag_key, t.tag, t.source
                FROM item_folder_tags AS t JOIN media_items AS c ON c.id = t.item_id
                WHERE c.library_id = @LibraryId AND c.parent_id IS NOT NULL
                ON CONFLICT (item_id, tag_key) DO NOTHING
                """,
                parameters,
                transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private sealed class KeyRow
    {
        public Guid ItemId { get; set; }

        public required string TagKey { get; set; }
    }
}
