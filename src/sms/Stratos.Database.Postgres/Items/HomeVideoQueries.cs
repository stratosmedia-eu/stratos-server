// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Items.Queries;
using Stratos.Database.Postgres.Access;
using Stratos.Sdk.HomeVideos;

namespace Stratos.Database.Postgres.Items;

/// <summary>The PostgreSQL implementation of <see cref="IHomeVideoQueries"/>: one statement through the visibility filter.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class HomeVideoQueries(IDbConnectionFactory db) : IHomeVideoQueries
{
    // The recording time is the earliest file's time (media_item_files; one row per item even with several parts), the best the server knows without reading the file.
    private const string SelectVideos = """
        SELECT i.id, i.library_id, i.title, i.duration_ms, i.parent_id AS folder_id, folder.title AS folder_title,
               (SELECT MIN(f.modified_at) FROM media_item_files AS f WHERE f.media_item_id = i.id) AS taken_at
        FROM media_items AS i
        JOIN libraries AS l ON l.id = i.library_id
        LEFT JOIN media_items AS folder ON folder.id = i.parent_id
        WHERE i.kind = 'homeVideo' AND l.content = 'homeVideos'
          AND (@LibraryId IS NULL OR i.library_id = @LibraryId)
          AND 
        """ + Visibility.Item + """

        ORDER BY taken_at, i.id
        LIMIT @Limit
        """;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<HomeVideoFolderDto>> ListAsync(Guid profileId, Guid? libraryId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<Row>(new CommandDefinition(
            SelectVideos, new { ProfileId = profileId, LibraryId = libraryId, Limit = IHomeVideoQueries.MaxVideos }, cancellationToken: cancellationToken)).ConfigureAwait(false);

        // Rows come oldest first, so each folder's videos are in order and the folders follow their oldest video.
        return
        [
            .. rows.GroupBy(row => (row.LibraryId, row.FolderId))
                .Select(group => new HomeVideoFolderDto(
                    group.Key.LibraryId,
                    [.. group.Select(row => new HomeVideoDto(row.Id, row.Title, row.TakenAt, row.DurationMs))],
                    group.Key.FolderId,
                    group.First().FolderTitle)),
        ];
    }

    private sealed class Row
    {
        public Guid Id { get; init; }

        public Guid LibraryId { get; init; }

        public string Title { get; init; } = string.Empty;

        public long? DurationMs { get; init; }

        public Guid? FolderId { get; init; }

        public string? FolderTitle { get; init; }

        public DateTimeOffset? TakenAt { get; init; }
    }
}
