// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Microsoft.Data.Sqlite;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;
using Stratos.Core.Results;
using Stratos.Core.Store;

namespace Stratos.Database.Sqlite.Store;

/// <summary>The Sqlite implementation of <see cref="IPackageStoreRepository"/>: third-party rows only; the official row is never read, changed or removed here.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class PackageStoreRepository(IDbConnectionFactory db) : IPackageStoreRepository
{
    private const string Select = "SELECT id, name, url, added_at, public_keys FROM package_stores WHERE is_official = 0";

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ThirdPartyStore>> ListThirdPartyAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<PackageStoreRow>(new CommandDefinition(
            Select + " ORDER BY lower(name), id", cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => row.ToEntity())];
    }

    /// <inheritdoc/>
    public async Task<ThirdPartyStore?> GetThirdPartyAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<PackageStoreRow>(new CommandDefinition(
            Select + " AND id = @Id", new { Id = id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row?.ToEntity();
    }

    /// <inheritdoc/>
    public async Task<Result> AddThirdPartyAsync(ThirdPartyStore store, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        var row = PackageStoreRow.From(store);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        if (await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT count(*) FROM package_stores WHERE url = @Url", row, cancellationToken: cancellationToken)).ConfigureAwait(false) > 0)
        {
            return StoreErrors.UrlTaken;
        }

        try
        {
            await connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO package_stores (id, name, url, is_official, added_at, public_keys)
                VALUES (@Id, @Name, @Url, 0, @AddedAt, @PublicKeys)
                """,
                row,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return Result.Success();
        }
        catch (SqliteException exception)
        {
            // Another request added the same URL between the check and the insert.
            if (await IsUrlTakenAsync(exception, connection, cancellationToken).ConfigureAwait(false))
            {
                return StoreErrors.UrlTaken;
            }

            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<Result> RemoveThirdPartyAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        if (await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT count(*) FROM installed_apps WHERE store_id = @Id", new { Id = id }, cancellationToken: cancellationToken)).ConfigureAwait(false) > 0)
        {
            return StoreErrors.StoreInUse;
        }

        var removed = await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM package_stores WHERE id = @Id AND is_official = 0", new { Id = id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return removed > 0 ? Result.Success() : StoreErrors.StoreNotFound;
    }

    private static async Task<bool> IsUrlTakenAsync(SqliteException exception, System.Data.Common.DbConnection connection, CancellationToken cancellationToken) =>
        await SqliteConflict.GetUniqueRuleAsync(exception, connection, cancellationToken).ConfigureAwait(false) == "package_stores_url_key";
}
