// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Items.Queries;
using Stratos.Sdk;
using Stratos.Sdk.Paging;

namespace Stratos.Database.Postgres.Items;

/// <summary>The PostgreSQL implementation of <see cref="IUnratedItemQueries"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class UnratedItemQueries(IDbConnectionFactory db) : IUnratedItemQueries
{
    private const string Select = """
        SELECT i.id, i.title, i.kind, i.library_id, l.media_type
        FROM media_items AS i
        JOIN libraries AS l ON l.id = i.library_id
        WHERE i.kind <> 'moviePart' AND NOT EXISTS (
            SELECT 1 FROM media_item_ratings AS r
            WHERE r.media_item_id = i.id AND r.min_age IS NOT NULL)
        """;

    /// <inheritdoc/>
    public async Task<PagedResult<UnratedItem>> ListAsync(PageRequest page, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (!page.IsValid)
        {
            throw new ArgumentException("The page request is out of range. Validate or normalize it first.", nameof(page));
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var parameters = new { Limit = page.PageSize, page.Offset };
        var rows = await connection.QueryAsync<UnratedItemRow>(new CommandDefinition(
            Select + " ORDER BY i.sort_title COLLATE \"und-x-icu\", i.id LIMIT @Limit OFFSET @Offset",
            parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var total = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT count(*) FROM (" + Select + ") AS unrated",
            cancellationToken: cancellationToken)).ConfigureAwait(false);
        return PagedResult.Create([.. rows.Select(ToItem)], page, total);
    }

    private static UnratedItem ToItem(UnratedItemRow row) =>
        new(row.Id, row.Title, ItemKind.Create(row.Kind), row.LibraryId, EnumText.Parse<MediaType>(row.MediaType));

    private sealed record UnratedItemRow(Guid Id, string Title, string Kind, Guid LibraryId, string MediaType);
}
