// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Metadata;

namespace Stratos.Database.Postgres.Metadata;

/// <summary>The Postgres implementation of <see cref="IProviderResponseStore"/> (GAPS #10).</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class ProviderResponseStore(IDbConnectionFactory db) : IProviderResponseStore
{
    /// <inheritdoc/>
    public async Task<StoredProviderResponse?> GetAsync(string provider, string requestKey, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.QuerySingleOrDefaultAsync<StoredProviderResponse>(new CommandDefinition(
            """
            SELECT provider AS Provider, request_key AS RequestKey, body AS Body, fetched_at AS FetchedAt, next_refresh_at AS NextRefreshAt
            FROM provider_responses WHERE provider = @Provider AND request_key = @RequestKey
            """,
            new { Provider = provider, RequestKey = requestKey },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task SetAsync(StoredProviderResponse response, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(response);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO provider_responses (provider, request_key, body, fetched_at, next_refresh_at)
            VALUES (@Provider, @RequestKey, @Body, @FetchedAt, @NextRefreshAt)
            ON CONFLICT (provider, request_key) DO UPDATE
            SET body = EXCLUDED.body, fetched_at = EXCLUDED.fetched_at, next_refresh_at = EXCLUDED.next_refresh_at
            """,
            response,
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<int> DeleteFetchedBeforeAsync(string provider, DateTimeOffset fetchedBefore, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM provider_responses WHERE provider = @Provider AND fetched_at < @FetchedBefore",
            new { Provider = provider, FetchedBefore = fetchedBefore },
            cancellationToken: cancellationToken)).ConfigureAwait(false);
    }
}
