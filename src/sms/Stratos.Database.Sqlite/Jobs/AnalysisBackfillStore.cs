// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using System.Text.Json;
using Stratos.Core.Database;
using Stratos.Core.Jobs.Backfill;
using Stratos.Sdk;

namespace Stratos.Database.Sqlite.Jobs;

/// <summary>The Sqlite implementation of <see cref="IAnalysisBackfillStore"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class AnalysisBackfillStore(IDbConnectionFactory db) : IAnalysisBackfillStore
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<Guid>> ListItemIdsAsync(
        Guid? libraryId, IReadOnlyCollection<ItemKind> kinds, Guid? after, int limit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        if (kinds.Count == 0)
        {
            return [];
        }

        var parameters = new DynamicParameters();
        var where = new System.Text.StringBuilder("path IS NOT NULL AND kind IN (SELECT value FROM json_each(@Kinds))");
        var names = kinds.Select(kind => kind.Value).Distinct(StringComparer.Ordinal);
        parameters.Add("Kinds", JsonSerializer.Serialize(names));
        if (libraryId is { } library)
        {
            where.Append(" AND library_id = @LibraryId");
            parameters.Add("LibraryId", library);
        }

        if (after is { } cursor)
        {
            where.Append(" AND id > @After");
            parameters.Add("After", cursor);
        }

        parameters.Add("Limit", Math.Max(1, limit));
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var ids = await connection.QueryAsync<Guid>(new CommandDefinition(
            $"SELECT id FROM media_items WHERE {where} ORDER BY id LIMIT @Limit", parameters, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. ids];
    }

    /// <inheritdoc/>
    public async Task<int> CountOpenJobsAsync(string jobKind, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM background_jobs WHERE kind = @Kind AND state IN ('queued', 'running')",
            new { Kind = jobKind },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }
}
