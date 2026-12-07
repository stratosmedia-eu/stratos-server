// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Microsoft.Data.Sqlite;
using Stratos.Core.Database;
using Stratos.Core.Database.Rows;
using Stratos.Core.Libraries;
using Stratos.Core.Results;

namespace Stratos.Database.Sqlite.Libraries;

/// <summary>The SQLite implementation of <see cref="ILibraryRepository"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class LibraryRepository(IDbConnectionFactory db) : ILibraryRepository
{
    private const string SelectLibrary = """
        SELECT id, name, media_type, content, plugin_id, owner_account_id, created_at, updated_at
        FROM libraries
        """;

    private const string SelectRoots = """
        SELECT id, library_id, kind, location, credentials_ref
        FROM library_roots
        """;

    private const string InsertLibrary = """
        INSERT INTO libraries (id, name, media_type, content, plugin_id, owner_account_id, created_at, updated_at)
        VALUES (@Id, @Name, @MediaType, @Content, @PluginId, @OwnerAccountId, @CreatedAt, @UpdatedAt)
        """;

    private const string UpdateLibrary = """
        UPDATE libraries
        SET name = @Name, media_type = @MediaType, content = @Content, plugin_id = @PluginId, created_at = @CreatedAt, updated_at = @UpdatedAt
        WHERE id = @Id
        """;

    private const string InsertRoot = """
        INSERT INTO library_roots (id, library_id, kind, location, credentials_ref)
        VALUES (@Id, @LibraryId, @Kind, @Location, @CredentialsRef)
        """;

    // A root that stays keeps its row: the scanner's state columns (last seen, offline since) are not ours to reset.
    private const string UpsertRoot = InsertRoot + """

        ON CONFLICT (id) DO UPDATE SET kind = EXCLUDED.kind, location = EXCLUDED.location, credentials_ref = EXCLUDED.credentials_ref
        WHERE library_roots.library_id = EXCLUDED.library_id
        """;

    private const string DeleteItemsOfRemovedRoots = """
        DELETE FROM media_items
        WHERE library_id = @LibraryId AND root_id IS NOT NULL AND root_id NOT IN (SELECT value FROM json_each(@KeptRootIds))
        """;

    private const string DeleteRemovedRoots = """
        DELETE FROM library_roots
        WHERE library_id = @LibraryId AND id NOT IN (SELECT value FROM json_each(@KeptRootIds))
        """;

    private const string CountItemsOfRoots = """
        SELECT COUNT(*) FROM media_items
        WHERE library_id = @LibraryId AND root_id IN (SELECT value FROM json_each(@RootIds))
        """;

    /// <inheritdoc/>
    public async Task<Library?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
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
        return row.ToEntity(roots);
    }

    /// <inheritdoc/>
    public async Task<LibraryRoot?> GetRootAsync(Guid rootId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<LibraryRootRow>(
            new CommandDefinition(SelectRoots + " WHERE id = @RootId", new { RootId = rootId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row?.ToEntity();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Library>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<LibraryRow>(
            new CommandDefinition(SelectLibrary + " ORDER BY name COLLATE stratos_unicode, id", cancellationToken: cancellationToken)).ConfigureAwait(false);
        var roots = (await connection.QueryAsync<LibraryRootRow>(
            new CommandDefinition(SelectRoots + " ORDER BY id", cancellationToken: cancellationToken)).ConfigureAwait(false))
            .ToLookup(root => root.LibraryId);
        return [.. rows.Select(row => row.ToEntity(roots[row.Id]))];
    }

    /// <inheritdoc/>
    public async Task<Result> AddAsync(Library library, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await connection.ExecuteAsync(new CommandDefinition(InsertLibrary, LibraryRow.From(library), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(InsertRoot, GetRootRows(library), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }
        catch (SqliteException exception)
        {
            if (GetConflict(await SqliteConflict.GetUniqueRuleAsync(exception, connection, cancellationToken).ConfigureAwait(false)) is { } error)
            {
                return error;
            }

            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<Result> UpdateAsync(Library library, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var updated = await connection.ExecuteAsync(new CommandDefinition(UpdateLibrary, LibraryRow.From(library), transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            if (updated == 0)
            {
                return LibraryErrors.NotFound(library.Id);
            }

            // Removed roots go first, with their items: the items' foreign key to the root is checked at commit.
            var removal = new { LibraryId = library.Id, KeptRootIds = library.Roots.Select(root => root.Id).ToArray() };
            await connection.ExecuteAsync(new CommandDefinition(DeleteItemsOfRemovedRoots, removal, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(DeleteRemovedRoots, removal, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);

            var rootRows = GetRootRows(library);
            var written = await connection.ExecuteAsync(new CommandDefinition(UpsertRoot, rootRows, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            if (written != rootRows.Length)
            {
                throw new InvalidOperationException("A root of the library belongs to another library.");
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }
        catch (SqliteException exception)
        {
            if (GetConflict(await SqliteConflict.GetUniqueRuleAsync(exception, connection, cancellationToken).ConfigureAwait(false)) is { } error)
            {
                return error;
            }

            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var deleted = await connection.ExecuteAsync(
            new CommandDefinition("DELETE FROM libraries WHERE id = @Id", new { Id = id }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return deleted > 0;
    }

    /// <inheritdoc/>
    public async Task<long> CountItemsInRootsAsync(Guid libraryId, IReadOnlyCollection<Guid> rootIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rootIds);

        if (rootIds.Count == 0)
        {
            return 0;
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteScalarAsync<long>(
            new CommandDefinition(CountItemsOfRoots, new { LibraryId = libraryId, RootIds = rootIds.ToArray() }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    private static LibraryRootRow[] GetRootRows(Library library) =>
        [.. library.Roots.Select(root => LibraryRootRow.From(library.Id, root))];

    private static Error? GetConflict(string? rule) => rule switch
    {
        "libraries_name_key" => LibraryErrors.NameTaken,
        "library_roots_location_key" => LibraryErrors.RootDuplicate,
        _ => null,
    };
}
