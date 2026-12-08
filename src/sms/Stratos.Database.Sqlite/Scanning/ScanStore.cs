// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Database.Sqlite.Scanning;

/// <summary>The SQLite implementation of <see cref="IScanStore"/> (migrations 0013 and 0015).</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class ScanStore(IDbConnectionFactory db) : IScanStore
{
    private const string UpsertFile = """
        INSERT INTO media_item_files (media_item_id, size_bytes, modified_at, missing_since, next_stage, stage_attempts, stage_error, stage_retry_at)
        VALUES (@ItemId, @SizeBytes, @ModifiedAt, NULL, @NextStage, 0, NULL, NULL)
        ON CONFLICT (media_item_id) DO UPDATE SET
            size_bytes = excluded.size_bytes, modified_at = excluded.modified_at, missing_since = NULL,
            next_stage = excluded.next_stage, stage_attempts = 0, stage_error = NULL, stage_retry_at = NULL
        """;

    // One pass removes the containers that have no child now; a series whose last season went this pass goes in the next.
    private const string DeleteEmptyContainers = """
        DELETE FROM media_items
        WHERE library_id = @LibraryId AND root_id IS NULL
          AND NOT EXISTS (SELECT 1 FROM media_items AS child WHERE child.parent_id = media_items.id)
        RETURNING id, kind
        """;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ScannedFile>> ListFilesAsync(Guid rootId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var parameters = new { RootId = rootId };
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO media_items (id, library_id, parent_id, root_id, kind, title, sort_title, year, path, index_number, external_ids, date_added, date_modified)
            SELECT p.id, film.library_id, film.id, p.root_id, 'moviePart', film.title, film.sort_title,
                   film.year, p.path, p.part_number, '{}', film.date_added, film.date_modified
            FROM media_item_parts AS p JOIN media_items AS film ON film.id = p.media_item_id
            WHERE p.root_id = @RootId AND film.kind = 'movie' AND p.part_number IS NOT NULL AND p.version_name IS NULL
              AND NOT EXISTS (SELECT 1 FROM media_items AS part WHERE part.id = p.id)
            ON CONFLICT DO NOTHING;

            INSERT INTO media_item_files (media_item_id, size_bytes, modified_at, missing_since, next_stage, stage_attempts)
            SELECT p.id, p.size_bytes, p.modified_at, p.missing_since, 'probing', 0
            FROM media_item_parts AS p JOIN media_items AS part ON part.id = p.id AND part.parent_id = p.media_item_id
            WHERE p.root_id = @RootId AND part.kind = 'moviePart'
              AND NOT EXISTS (SELECT 1 FROM media_item_files AS f WHERE f.media_item_id = p.id)
            ON CONFLICT (media_item_id) DO NOTHING;
            """,
            parameters, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var rows = await connection.QueryAsync<FileRow>(new CommandDefinition(
            """
            SELECT i.id AS item_id, i.path, f.size_bytes, f.modified_at, f.missing_since, NULL AS part_id
            FROM media_items AS i LEFT JOIN media_item_files AS f ON f.media_item_id = i.id
            WHERE i.root_id = @RootId AND i.kind <> 'moviePart'
            UNION ALL
            SELECT p.media_item_id, p.path, p.size_bytes, p.modified_at, p.missing_since, p.id
            FROM media_item_parts AS p
            WHERE p.root_id = @RootId
            """,
            parameters, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(row => new ScannedFile(row.ItemId, row.Path, row.SizeBytes, row.ModifiedAt, row.MissingSince, row.PartId))];
    }

    /// <inheritdoc/>
    public async Task SaveFileAsync(Guid itemId, long sizeBytes, DateTimeOffset modifiedAt, ScanPhase? nextStage, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            UpsertFile,
            new { ItemId = itemId, SizeBytes = sizeBytes, ModifiedAt = modifiedAt, NextStage = ToText(nextStage) },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<int> MarkMissingAsync(IReadOnlyCollection<Guid> itemIds, DateTimeOffset since, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        if (itemIds.Count == 0)
        {
            return 0;
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);

        // An item without a file row (added another way) gets one, so that its missing mark has a place.
        return await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO media_item_files (media_item_id, size_bytes, modified_at, missing_since, next_stage, stage_attempts)
            SELECT id, 0, @Since, @Since, NULL, 0 FROM media_items WHERE id IN (SELECT value FROM json_each(@ItemIds))
            ON CONFLICT (media_item_id) DO UPDATE SET missing_since = excluded.missing_since
            WHERE media_item_files.missing_since IS NULL
            """,
            new { ItemIds = itemIds.ToArray(), Since = since },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<int> ClearMissingAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        if (itemIds.Count == 0)
        {
            return 0;
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE media_item_files SET missing_since = NULL WHERE media_item_id IN (SELECT value FROM json_each(@ItemIds)) AND missing_since IS NOT NULL",
            new { ItemIds = itemIds.ToArray() },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Guid>> ListMissingSinceBeforeAsync(Guid rootId, DateTimeOffset before, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var ids = await connection.QueryAsync<Guid>(new CommandDefinition(
            """
            SELECT i.id FROM media_items AS i JOIN media_item_files AS f ON f.media_item_id = i.id
            WHERE i.root_id = @RootId AND f.missing_since < @Before
            ORDER BY f.missing_since, i.id
            """,
            new { RootId = rootId, Before = before },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. ids];
    }

    /// <inheritdoc/>
    public async Task<Guid?> FindContainerAsync(Guid libraryId, Guid? parentId, ItemKind kind, string title, int? year, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.QueryFirstOrDefaultAsync<Guid?>(new CommandDefinition(
            """
            SELECT id FROM media_items
            WHERE library_id = @LibraryId AND root_id IS NULL AND parent_id IS @ParentId
              AND kind = @Kind AND title = @Title AND year IS @Year
            ORDER BY date_added, id
            LIMIT 1
            """,
            new { LibraryId = libraryId, ParentId = parentId, Kind = kind.Value, Title = title, Year = year },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Guid?> FindFileItemAsync(Guid libraryId, Guid? parentId, ItemKind kind, string title, int? year, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.QueryFirstOrDefaultAsync<Guid?>(new CommandDefinition(
            """
            SELECT id FROM media_items
            WHERE library_id = @LibraryId AND root_id IS NOT NULL AND parent_id IS @ParentId
              AND kind = @Kind AND title = @Title AND year IS @Year
            ORDER BY date_added, id
            LIMIT 1
            """,
            new { LibraryId = libraryId, ParentId = parentId, Kind = kind.Value, Title = title, Year = year },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task AddPartAsync(ItemPart part, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(part);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO media_item_parts (id, media_item_id, root_id, path, part_number, version_name, size_bytes, modified_at, missing_since)
            VALUES (@Id, @ItemId, @RootId, @Path, @PartNumber, @VersionName, @SizeBytes, @ModifiedAt, NULL)
            """,
            part,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task SavePartAsync(Guid partId, long sizeBytes, DateTimeOffset modifiedAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE media_item_parts SET size_bytes = @SizeBytes, modified_at = @ModifiedAt, missing_since = NULL WHERE id = @PartId",
            new { PartId = partId, SizeBytes = sizeBytes, ModifiedAt = modifiedAt },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<int> MarkPartsMissingAsync(IReadOnlyCollection<Guid> partIds, DateTimeOffset since, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(partIds);
        if (partIds.Count == 0)
        {
            return 0;
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE media_item_parts SET missing_since = @Since WHERE id IN (SELECT value FROM json_each(@Ids)) AND missing_since IS NULL",
            new { Ids = partIds.ToArray(), Since = since },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<int> ClearPartsMissingAsync(IReadOnlyCollection<Guid> partIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(partIds);
        if (partIds.Count == 0)
        {
            return 0;
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE media_item_parts SET missing_since = NULL WHERE id IN (SELECT value FROM json_each(@Ids)) AND missing_since IS NOT NULL",
            new { Ids = partIds.ToArray() },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<MissingPart>> ListPartsMissingSinceBeforeAsync(Guid rootId, DateTimeOffset before, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<(Guid Id, Guid ItemId)>(new CommandDefinition(
            """
            SELECT id, media_item_id AS item_id FROM media_item_parts
            WHERE root_id = @RootId AND missing_since < @Before
            ORDER BY missing_since, id
            """,
            new { RootId = rootId, Before = before },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => new MissingPart(row.Id, row.ItemId))];
    }

    /// <inheritdoc/>
    public async Task<bool> DeletePartAsync(Guid partId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM media_item_parts WHERE id = @PartId",
            new { PartId = partId },
            cancellationToken: cancellationToken)).ConfigureAwait(false) > 0;
    }

    /// <inheritdoc/>
    public async Task<bool> PromoteFirstPartAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var part = await connection.QueryFirstOrDefaultAsync<PartRow>(new CommandDefinition(
            """
            SELECT p.id, p.root_id, p.path, p.size_bytes, p.modified_at, p.missing_since,
                   file.id IS NOT NULL AS has_playback_row, file.duration_ms
            FROM media_item_parts AS p LEFT JOIN media_items AS file ON file.id = p.id AND file.kind = 'moviePart'
            WHERE p.media_item_id = @ItemId
            ORDER BY (p.missing_since IS NOT NULL), p.part_number IS NULL, p.part_number, p.path
            LIMIT 1
            """,
            new { ItemId = itemId },
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (part is null)
        {
            return false;
        }

        if (part.HasPlaybackRow)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                """
                DELETE FROM media_streams WHERE media_item_id = @ItemId;
                UPDATE media_streams SET media_item_id = @ItemId WHERE media_item_id = @Id;
                """,
                new { ItemId = itemId, part.Id }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        // Deleting the scan part frees the playable row's path. The film keeps its own UUID and progress.
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM media_item_parts WHERE id = @Id", new { part.Id }, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE media_items SET root_id = @RootId, path = @Path,
                duration_ms = CASE WHEN @HasPlaybackRow THEN @DurationMs ELSE duration_ms END
            WHERE id = @ItemId
            """,
            new { ItemId = itemId, part.RootId, part.Path, part.HasPlaybackRow, part.DurationMs },
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO media_item_files (media_item_id, size_bytes, modified_at, missing_since, next_stage, stage_attempts)
            VALUES (@ItemId, @SizeBytes, @ModifiedAt, @MissingSince, @NextStage, 0)
            ON CONFLICT (media_item_id) DO UPDATE SET
                size_bytes = excluded.size_bytes, modified_at = excluded.modified_at, missing_since = excluded.missing_since,
                next_stage = CASE WHEN @HasPlaybackRow THEN @NextStage ELSE media_item_files.next_stage END
            """,
            new
            {
                ItemId = itemId, part.SizeBytes, part.ModifiedAt, part.MissingSince, part.HasPlaybackRow,
                NextStage = part.HasPlaybackRow && part.DurationMs is null ? "probing" : null,
            },
            transaction,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RemovedContainer>> DeleteEmptyContainersAsync(Guid libraryId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var removed = new List<RemovedContainer>();
        while (true)
        {
            var rows = (await connection.QueryAsync<ContainerRow>(new CommandDefinition(
                DeleteEmptyContainers, new { LibraryId = libraryId }, cancellationToken: cancellationToken)).ConfigureAwait(false)).ToArray();
            if (rows.Length == 0)
            {
                return removed;
            }

            removed.AddRange(rows.Select(row => new RemovedContainer(row.Id, ItemKind.Create(row.Kind))));
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PendingStage>> ListDueStagesAsync(Guid libraryId, DateTimeOffset now, int maxAttempts, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<StageRow>(new CommandDefinition(
            """
            SELECT f.media_item_id AS item_id, f.next_stage, f.stage_attempts
            FROM media_item_files AS f JOIN media_items AS i ON i.id = f.media_item_id
            WHERE i.library_id = @LibraryId AND f.next_stage IS NOT NULL AND f.missing_since IS NULL
              AND f.stage_attempts < @MaxAttempts AND (f.stage_retry_at IS NULL OR f.stage_retry_at <= @Now)
            ORDER BY i.date_added, i.id
            """,
            new { LibraryId = libraryId, Now = now, MaxAttempts = maxAttempts },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => new PendingStage(row.ItemId, EnumText.Parse<ScanPhase>(row.NextStage), row.StageAttempts))];
    }

    /// <inheritdoc/>
    public async Task SetStageAsync(Guid itemId, ScanPhase? nextStage, int attempts, string? failure, DateTimeOffset? retryAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE media_item_files
            SET next_stage = @NextStage, stage_attempts = @Attempts, stage_error = @Error, stage_retry_at = @RetryAt
            WHERE media_item_id = @ItemId
            """,
            new { ItemId = itemId, NextStage = ToText(nextStage), Attempts = attempts, Error = failure, RetryAt = retryAt },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<int> GetLookupAttemptsAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT lookup_attempts FROM media_item_files WHERE media_item_id = @ItemId",
            new { ItemId = itemId },
            cancellationToken: cancellationToken)).ConfigureAwait(false) ?? 0;
    }

    /// <inheritdoc/>
    public async Task SetLookupAsync(Guid itemId, int attempts, DateTimeOffset? retryAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE media_item_files SET lookup_attempts = @Attempts, lookup_retry_at = @RetryAt WHERE media_item_id = @ItemId",
            new { ItemId = itemId, Attempts = attempts, RetryAt = retryAt },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<int> RequeueDueLookupsAsync(Guid libraryId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE media_item_files
            SET next_stage = 'fetchingMetadata', stage_attempts = 0, stage_error = NULL, stage_retry_at = NULL, lookup_retry_at = NULL
            WHERE next_stage IS NULL AND missing_since IS NULL AND lookup_retry_at IS NOT NULL AND lookup_retry_at <= @Now
              AND media_item_id IN (SELECT id FROM media_items WHERE library_id = @LibraryId AND kind <> 'moviePart')
            """,
            new { LibraryId = libraryId, Now = now },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<bool> QueueMetadataAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE media_item_files
            SET next_stage = 'fetchingMetadata', stage_attempts = 0, stage_error = NULL, stage_retry_at = NULL,
                lookup_attempts = 0, lookup_retry_at = NULL
            WHERE media_item_id = @ItemId AND missing_since IS NULL
              AND EXISTS (SELECT 1 FROM media_items WHERE id = media_item_files.media_item_id AND kind <> 'moviePart')
            """,
            new { ItemId = itemId },
            cancellationToken: cancellationToken)).ConfigureAwait(false) > 0;
    }

    /// <inheritdoc/>
    public async Task<int> QueueMetadataManyAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        if (itemIds.Count == 0)
        {
            return 0;
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE media_item_files
            SET next_stage = 'fetchingMetadata', stage_attempts = 0, stage_error = NULL, stage_retry_at = NULL,
                lookup_attempts = 0, lookup_retry_at = NULL
            WHERE media_item_id IN (SELECT value FROM json_each(@ItemIds)) AND missing_since IS NULL
              AND EXISTS (SELECT 1 FROM media_items WHERE id = media_item_files.media_item_id AND kind <> 'moviePart')
            """,
            new { ItemIds = itemIds.ToArray() },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<int> ResetStageFailuresAsync(Guid libraryId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE media_item_files SET stage_attempts = 0, stage_retry_at = NULL
            WHERE stage_attempts > 0
              AND media_item_id IN (SELECT id FROM media_items WHERE library_id = @LibraryId)
            """,
            new { LibraryId = libraryId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<bool> MarkRootOfflineAsync(Guid rootId, DateTimeOffset since, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE library_roots SET offline_since = @Since WHERE id = @RootId AND offline_since IS NULL",
            new { RootId = rootId, Since = since },
            cancellationToken: cancellationToken)).ConfigureAwait(false) > 0;
    }

    /// <inheritdoc/>
    public async Task<bool> MarkRootOnlineAsync(Guid rootId, DateTimeOffset seenAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE library_roots SET offline_since = NULL, last_seen_at = @SeenAt WHERE id = @RootId AND offline_since IS NOT NULL",
            new { RootId = rootId, SeenAt = seenAt },
            cancellationToken: cancellationToken)).ConfigureAwait(false) > 0;
    }

    /// <inheritdoc/>
    public async Task MarkRootScannedAsync(Guid rootId, DateTimeOffset scannedAt, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE library_roots SET last_scan_at = @ScannedAt WHERE id = @RootId",
            new { RootId = rootId, ScannedAt = scannedAt },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    private static string? ToText(ScanPhase? stage) => stage is { } value ? EnumText.ToText(value) : null;

    private sealed class FileRow
    {
        public Guid ItemId { get; set; }

        public required string Path { get; set; }

        public long? SizeBytes { get; set; }

        public DateTimeOffset? ModifiedAt { get; set; }

        public DateTimeOffset? MissingSince { get; set; }

        public Guid? PartId { get; set; }
    }

    private sealed class PartRow
    {
        public Guid Id { get; set; }

        public Guid RootId { get; set; }

        public required string Path { get; set; }

        public long SizeBytes { get; set; }

        public DateTimeOffset ModifiedAt { get; set; }

        public DateTimeOffset? MissingSince { get; set; }

        public bool HasPlaybackRow { get; set; }

        public long? DurationMs { get; set; }
    }

    private sealed class ContainerRow
    {
        public Guid Id { get; set; }

        public required string Kind { get; set; }
    }

    private sealed class StageRow
    {
        public Guid ItemId { get; set; }

        public required string NextStage { get; set; }

        public int StageAttempts { get; set; }
    }
}
