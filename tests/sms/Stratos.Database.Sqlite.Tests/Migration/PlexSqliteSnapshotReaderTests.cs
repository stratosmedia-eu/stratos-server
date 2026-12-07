// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Data.Sqlite;
using Stratos.Core.Migration.Plex;
using Stratos.Database.Sqlite.Migration;

namespace Stratos.Database.Sqlite.Tests.Migration;

/// <summary>Tests the reader of Plex's database (MIG-01.2) on a small invented file with only the tables it needs.</summary>
public sealed class PlexSqliteSnapshotReaderTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("stratos-plex-test-").FullName;

    /// <summary>Removes the invented files.</summary>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Create(string script)
    {
        var path = Path.Combine(_folder, "library.db");
        var connectionString = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString();
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = script;
        command.ExecuteNonQuery();
        return path;
    }

    private const string Schema = """
        CREATE TABLE metadata_items (id INTEGER PRIMARY KEY, metadata_type INTEGER, parent_id INTEGER, guid TEXT, title TEXT, "index" INTEGER, user_thumb_url TEXT, deleted_at INTEGER);
        CREATE TABLE media_items (id INTEGER PRIMARY KEY, metadata_item_id INTEGER, deleted_at INTEGER);
        CREATE TABLE media_parts (id INTEGER PRIMARY KEY, media_item_id INTEGER, file TEXT, size INTEGER, deleted_at INTEGER);
        CREATE TABLE tags (id INTEGER PRIMARY KEY, tag TEXT, tag_type INTEGER);
        CREATE TABLE taggings (id INTEGER PRIMARY KEY, metadata_item_id INTEGER, tag_id INTEGER, text TEXT, time_offset INTEGER, end_time_offset INTEGER);
        CREATE TABLE metadata_item_settings (id INTEGER PRIMARY KEY, account_id INTEGER, guid TEXT, rating REAL, view_offset INTEGER, view_count INTEGER, last_viewed_at INTEGER);
        CREATE TABLE play_queue_generators (id INTEGER PRIMARY KEY, playlist_id INTEGER, metadata_item_id INTEGER, uri TEXT);
        """;

    /// <summary>Verifies that items, files, IDs, states, markers, collections and playlists are read, and that deleted items stay out.</summary>
    [Fact]
    public async Task ReadAsync_SmallDatabase_ReadsEverything()
    {
        // Arrange
        var path = Create(Schema + """
            INSERT INTO metadata_items VALUES (1, 1, NULL, 'plex://movie/a', 'Film A', NULL, 'upload://posters/p', NULL);
            INSERT INTO metadata_items VALUES (2, 2, NULL, 'plex://show/b', 'Show B', NULL, NULL, NULL);
            INSERT INTO metadata_items VALUES (3, 3, 2, 'plex://season/c', 'Season', 1, NULL, NULL);
            INSERT INTO metadata_items VALUES (4, 4, 3, 'plex://episode/d', 'Ep', 2, NULL, NULL);
            INSERT INTO metadata_items VALUES (5, 1, NULL, 'plex://movie/gone', 'Gone', NULL, NULL, 1);
            INSERT INTO metadata_items VALUES (6, 18, NULL, 'collection://x', 'Set X', NULL, 'metadata://posters/q', NULL);
            INSERT INTO metadata_items VALUES (7, 15, NULL, 'playlist://y', 'List Y', NULL, NULL, NULL);
            INSERT INTO media_items VALUES (1, 1, NULL);
            INSERT INTO media_parts VALUES (1, 1, '/data/a.mkv', 1234, NULL);
            INSERT INTO tags VALUES (1, 'tmdb://603', 314), (2, 'imdb://tt1', 314), (3, 'intro', 12), (4, 'Set X', 2), (5, 'plex://collection/zz', 315);
            INSERT INTO taggings VALUES (1, 1, 1, NULL, NULL, NULL), (2, 1, 2, NULL, NULL, NULL), (3, 4, 3, 'intro', 1000, 5000), (4, 1, 4, NULL, NULL, NULL), (5, 1, 5, NULL, NULL, NULL);
            INSERT INTO metadata_item_settings VALUES (1, 9, 'plex://movie/a', 7.5, 2500, 2, 1700000000);
            INSERT INTO play_queue_generators VALUES (1, 7, NULL, 'library://x/directory/y');
            """);

        // Act
        var result = await new PlexSqliteSnapshotReader().ReadAsync(path, TestContext.Current.CancellationToken);

        // Assert
        var snapshot = result.Value;
        snapshot.Items.Select(item => item.Id).Should().BeEquivalentTo([1L, 2L, 3L, 4L]);
        var film = snapshot.Items.Single(item => item.Id == 1);
        film.ExternalIds.Should().Equal(new Dictionary<string, string> { ["tmdb"] = "603", ["imdb"] = "tt1" });
        film.Files.Should().Equal(new PlexFile("/data/a.mkv", 1234));
        film.PosterUrl.Should().Be("upload://posters/p");
        snapshot.Items.Single(item => item.Id == 4).ParentId.Should().Be(3);
        snapshot.WatchStates.Should().Equal(new PlexWatchState(9, "plex://movie/a", 2500, 2, 7.5, 1700000000));
        snapshot.Markers.Should().Equal(new PlexMarker(4, "intro", 1000, 5000));
        snapshot.Collections.Should().ContainSingle().Which.Should().Match<PlexCollectionGroup>(c => c.Name == "Set X" && c.MemberIds.Count == 1 && c.MemberIds[0] == 1 && c.PosterUrl == "metadata://posters/q");
        snapshot.Playlists.Should().ContainSingle().Which.Should().Match<PlexPlaylist>(p => p.IsSmart && p.MemberIds.Count == 0);
    }

    /// <summary>Verifies that a file which is not a Plex database, or is missing a needed column, is refused with an error and not an exception.</summary>
    [Fact]
    public async Task ReadAsync_NotPlex_ReturnsError()
    {
        // Arrange
        var other = Create("CREATE TABLE metadata_items (id INTEGER PRIMARY KEY);");
        var garbage = Path.Combine(_folder, "garbage.db");
        await File.WriteAllTextAsync(garbage, "not a database", TestContext.Current.CancellationToken);
        var reader = new PlexSqliteSnapshotReader();

        // Act
        var wrongSchema = await reader.ReadAsync(other, TestContext.Current.CancellationToken);
        var notSqlite = await reader.ReadAsync(garbage, TestContext.Current.CancellationToken);
        var missing = await reader.ReadAsync(Path.Combine(_folder, "missing.db"), TestContext.Current.CancellationToken);

        // Assert
        wrongSchema.Error.Code.Should().Be("plexImport.schemaUnknown");
        notSqlite.Error.Code.Should().Be("plexImport.databaseUnreadable");
        missing.Error.Code.Should().Be("plexImport.databaseUnreadable");
    }
}
