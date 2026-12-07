// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;
using Stratos.Core.Libraries.Queries;
using Stratos.Database.Postgres.Access;
using Stratos.Sdk.Libraries;

namespace Stratos.Database.Postgres.Libraries;

/// <summary>The PostgreSQL implementation of <see cref="ILibraryQueries"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class LibraryQueries(IDbConnectionFactory db) : ILibraryQueries
{
    private const string SelectLibrary = """
        SELECT id, name, media_type, content, plugin_id, owner_account_id, created_at, updated_at
        FROM libraries
        """;

    private const string SelectVisibleLibraries = """
        SELECT l.id, l.name, l.media_type, l.content, l.plugin_id, l.owner_account_id, l.created_at, l.updated_at
        FROM libraries AS l
        """;

    private const string SelectRoots = """
        SELECT id, library_id, kind, location, credentials_ref, offline_since, last_seen_at, last_scan_at
        FROM library_roots
        """;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<LibraryDto>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<LibraryRow>(
            new CommandDefinition(SelectLibrary + " ORDER BY name COLLATE \"und-x-icu\", id", cancellationToken: cancellationToken)).ConfigureAwait(false);
        var roots = (await connection.QueryAsync<LibraryRootRow>(
            new CommandDefinition(SelectRoots + " ORDER BY id", cancellationToken: cancellationToken)).ConfigureAwait(false))
            .ToLookup(root => root.LibraryId);
        return [.. rows.Select(row => row.ToDto(roots[row.Id]))];
    }

    /// <inheritdoc/>
    public async Task<LibraryDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<LibraryRow>(
            new CommandDefinition(SelectLibrary + " WHERE id = @Id", new { Id = id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var roots = await connection.QueryAsync<LibraryRootRow>(
            new CommandDefinition(SelectRoots + " WHERE library_id = @Id ORDER BY id", new { Id = id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row.ToDto(roots);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<LibraryDto>> ListVisibleAsync(Guid profileId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<LibraryRow>(
            new CommandDefinition(
                SelectVisibleLibraries + " WHERE " + Visibility.Library + " ORDER BY l.name COLLATE \"und-x-icu\", l.id",
                new { ProfileId = profileId },
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => row.ToDto([]) with { Roots = null })];
    }
}
