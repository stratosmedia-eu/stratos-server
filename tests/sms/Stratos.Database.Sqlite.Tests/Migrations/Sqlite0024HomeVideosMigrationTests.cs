// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Microsoft.Data.Sqlite;

namespace Stratos.Database.Sqlite.Tests.Migrations;

/// <summary>
/// Tests SQLite's migration 0024 (HOMEVID-01), which widens the content check of <c>libraries</c> by editing the stored
/// schema and adds the owner and the shares: with data in place it keeps every row of the tables below <c>libraries</c>,
/// keeps their foreign keys, and connections opened before it see the new rule.
/// </summary>
/// <param name="sqlite">The fixture shared by the test assembly.</param>
public sealed class Sqlite0024HomeVideosMigrationTests(SqliteFixture sqlite)
{
    private const string Prefix = "Stratos.Database.Sqlite.migrations.";

    /// <summary>Verifies that migrating a database with a library, a root, and an item keeps all three and allows home-video libraries with an owner.</summary>
    [Fact]
    public async Task Migration0024_DataInPlace_KeepsChildrenAndAllowsHomeVideos()
    {
        // Arrange: every script before 0024, then a library with a root and an item.
        var cancel = TestContext.Current.CancellationToken;
        var connectionString = sqlite.CreateDatabase();
        SqliteConnections.EnsureDirectory(connectionString);
        await using var connection = SqliteConnections.Open(connectionString, pooled: false);
        foreach (var script in Scripts().TakeWhile(name => string.CompareOrdinal(name, Prefix + "0024") < 0))
        {
            await RunAsync(connection, script, cancel);
        }

        const string now = "2026-10-17T09:00:00.000000Z";
        var libraryId = Guid.CreateVersion7().ToString("D");
        var rootId = Guid.CreateVersion7().ToString("D");
        var itemId = Guid.CreateVersion7().ToString("D");
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO libraries (id, name, media_type, plugin_id, created_at, updated_at) VALUES (@libraryId, 'Filmovi', 'video', 'video', @now, @now)",
            new { libraryId, now }, cancellationToken: cancel));
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO library_roots (id, library_id, kind, location) VALUES (@rootId, @libraryId, 'local', '/media/films')",
            new { rootId, libraryId }, cancellationToken: cancel));
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO media_items (id, library_id, kind, title, sort_title, external_ids, date_added, date_modified) VALUES (@itemId, @libraryId, 'movie', 'Alien', 'Alien', '{}', @now, @now)",
            new { itemId, libraryId, now }, cancellationToken: cancel));
        await using var before = SqliteConnections.Open(connectionString, pooled: false);
        (await before.ExecuteScalarAsync<long>(new CommandDefinition("SELECT count(*) FROM libraries", cancellationToken: cancel))).Should().Be(1);

        // Act
        await RunAsync(connection, Prefix + "0024_add_home_videos.sql", cancel);

        // Assert: the children are all there and still point at libraries.
        (await connection.ExecuteScalarAsync<long>(new CommandDefinition("SELECT count(*) FROM library_roots", cancellationToken: cancel))).Should().Be(1);
        (await connection.ExecuteScalarAsync<long>(new CommandDefinition("SELECT count(*) FROM media_items", cancellationToken: cancel))).Should().Be(1);
        (await connection.QueryAsync(new CommandDefinition("PRAGMA foreign_key_check", cancellationToken: cancel))).Should().BeEmpty();
        (await connection.ExecuteScalarAsync<string>(new CommandDefinition("PRAGMA integrity_check", cancellationToken: cancel))).Should().Be("ok");
        (await connection.ExecuteScalarAsync<string>(new CommandDefinition("SELECT sql FROM sqlite_schema WHERE name = 'library_roots'", cancellationToken: cancel)))
            .Should().Contain("REFERENCES libraries (id) ON DELETE CASCADE");

        // The new content is allowed with an owner, also on a connection opened before; without an owner it is refused.
        var accountId = Guid.CreateVersion7().ToString("D");
        await before.ExecuteAsync(new CommandDefinition(
            "INSERT INTO accounts (id, email, password_hash, is_server_admin, max_concurrent_streams, is_household, created_at, updated_at) VALUES (@accountId, 'owner@example.test', 'hash', 0, 2, 0, @now, @now)",
            new { accountId, now }, cancellationToken: cancel));
        await before.ExecuteAsync(new CommandDefinition(
            "INSERT INTO libraries (id, name, media_type, plugin_id, created_at, updated_at, content, owner_account_id) VALUES (@id, 'Kućni videi', 'video', 'video', @now, @now, 'homeVideos', @accountId)",
            new { id = Guid.CreateVersion7().ToString("D"), now, accountId }, cancellationToken: cancel));
        var ownerless = () => connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO libraries (id, name, media_type, plugin_id, created_at, updated_at, content) VALUES (@id, 'Bez vlasnika', 'video', 'video', @now, @now, 'homeVideos')",
            new { id = Guid.CreateVersion7().ToString("D"), now }, cancellationToken: cancel));
        await ownerless.Should().ThrowAsync<SqliteException>().WithMessage("*libraries_owner_only_for_home_videos*");
        var unknown = () => connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO libraries (id, name, media_type, plugin_id, created_at, updated_at, content) VALUES (@id, 'Igre', 'video', 'video', @now, @now, 'games')",
            new { id = Guid.CreateVersion7().ToString("D"), now }, cancellationToken: cancel));
        await unknown.Should().ThrowAsync<SqliteException>().WithMessage("*libraries_content_known*");

        // Cascades still work through the edited parent.
        await connection.ExecuteAsync(new CommandDefinition("DELETE FROM libraries WHERE id = @libraryId", new { libraryId }, cancellationToken: cancel));
        (await connection.ExecuteScalarAsync<long>(new CommandDefinition("SELECT count(*) FROM media_items", cancellationToken: cancel))).Should().Be(0);
    }

    private static IEnumerable<string> Scripts() =>
        typeof(SqliteDatabase).Assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal) && name.EndsWith(".sql", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

    // Each script in a transaction of its own, as the migration runner runs them.
    private static async Task RunAsync(SqliteConnection connection, string resource, CancellationToken cancellationToken)
    {
        await using var stream = typeof(SqliteDatabase).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"No script {resource}.");
        using var reader = new StreamReader(stream);
        var script = await reader.ReadToEndAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(script, transaction: transaction, cancellationToken: cancellationToken));
        await transaction.CommitAsync(cancellationToken);
    }
}
