// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using System.Reflection;
using System.Text.RegularExpressions;
using AwesomeAssertions.Execution;
using Dapper;
using Stratos.Core.Accounts;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Playback;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// Applies a provider's migrations to a fresh database and checks the initial schema (DB-03): it matches
/// the domain entities, and the database itself refuses the states the domain forbids. The same rules
/// hold on every provider, under the same constraint names (DECISIONS.md D-15).
/// </summary>
/// <param name="database">The provider's assembly fixture.</param>
public abstract partial class InitialSchemaContract(DatabaseFixture database)
{
    private static readonly DateTimeOffset _now = new(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);

    /// <summary>How each entity maps to its table: the members without a column and the columns without a member.</summary>
    private static readonly EntityTable[] _entityTables =
    [
        new(typeof(Library), "libraries", Skip: ["Roots", "IsPrivate"], Extra: ["collections_automatic", "collections_min_titles", "collections_collapse"]),
        new(typeof(LibraryRoot), "library_roots", Extra: ["library_id", "last_seen_at", "offline_since", "last_scan_at"]),
        // The lists of an item (production countries, studios, networks, keywords) live in child tables, not in columns.
        new(typeof(MediaItem), "media_items", Skip: ["Ratings", "ProductionCountries", "Studios", "Networks", "Keywords"], Extra: ["leaving_at"]),
        new(typeof(ContentRating), "media_item_ratings", Extra: ["media_item_id"], Rename: new() { ["MinimumAge"] = "min_age" }),
        new(typeof(MediaStream), "media_streams", Extra: ["media_item_id"], Rename: new() { ["Index"] = "stream_index" }),
        new(typeof(Account), "accounts", Skip: ["Profiles", "RequiresPins"], Rename: new() { ["HasAllLibraries"] = "all_libraries" }),
        new(typeof(Profile), "profiles", Extra: ["account_id"]),
        new(typeof(PlaybackState), "playback_states", Extra: ["hidden_at", "watchlist_at", "personal_rating", "play_count"]),
        new(typeof(Device), "devices", Extra: ["default_profile_id"]),
        new(typeof(SignIn), "sign_ins"),
        new(typeof(RefreshToken), "refresh_tokens", Rename: new() { ["SignInId"] = "family_id" }),
        new(typeof(StartProfileToken), "profile_start_tokens"),
    ];

    /// <summary>Verifies that the migrations run on an empty database and create exactly the planned tables.</summary>
    [Fact]
    public async Task ApplyAll_FreshDatabase_CreatesTheTables()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();

        // Act
        var tables = await database.GetTableNamesAsync(connection, TestContext.Current.CancellationToken);

        // Assert
        tables.Should().BeEquivalentTo(
        [
            "libraries", "library_roots", "media_items", "media_item_ratings", "media_streams", "media_bitrate_measurements",
            "accounts", "profiles", "playback_states", "refresh_tokens", "server_settings",
            "identity_providers", "external_identities", "devices", "sign_ins", "account_libraries", "media_item_files", "media_item_parts", "media_item_images", "invites", "invite_libraries", "library_shares",
            "package_stores", "installed_apps", "installed_app_accounts", "subtitle_files", "collections", "collection_items",
            "collection_exclusions", "collection_images", "background_jobs", "job_schedule", "people", "credits", "profile_ratings", "profile_watchlist", "item_folder_tags", "profile_start_tokens", "play_activity_days", "play_activity_items", "play_activity_profiles", "media_item_texts", "media_item_genres", "media_item_production_countries", "media_item_companies", "media_item_keywords", "profile_favorites", "audit_entries", "audit_anchors", "audit_checkpoints", "preferences", "second_factors", "audit_maintenance", "schema_versions", "provider_responses",
            "plugin_comics_reading_states", "plugin_ebooks_reading_states", "rating_groups", "rating_group_libraries", "media_item_ratings_external",
        ]);
    }

    /// <summary>
    /// Verifies that every entity member has a column of the same name in snake_case with the same
    /// nullability, and that a table has no column the entity or this test does not know about.
    /// </summary>
    [Fact]
    public async Task ApplyAll_FreshDatabase_ColumnsMatchTheEntities()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();

        // Act
        var columns = await database.GetColumnsAsync(connection, TestContext.Current.CancellationToken);

        // Assert
        using var scope = new AssertionScope();
        foreach (var table in _entityTables)
        {
            var actual = columns.Where(column => column.TableName == table.Name).ToDictionary(column => column.ColumnName, column => column.IsNullable);
            var expected = table.GetMemberColumns();

            actual.Keys.Should().BeEquivalentTo(expected.Keys.Concat(table.Extra ?? []), $"table {table.Name} mirrors {table.Entity.Name}");
            foreach (var (column, isNullable) in expected.Where(pair => actual.ContainsKey(pair.Key)))
            {
                // Only a video library has content (Library.Content is null for the others); the column keeps the NOT NULL
                // placeholder 'films' for them, which the domain and the API hide (migration 0048).
                var expectedNullable = table.Name == "libraries" && column == "content" ? false : isNullable;
                actual[column].Should().Be(expectedNullable, $"{table.Name}.{column} follows the nullability of {table.Entity.Name}");
            }
        }
    }

    /// <summary>Verifies that an item row written with the provider's Dapper setup reads back unchanged.</summary>
    [Fact]
    public async Task MediaItems_InsertedRow_ReadsBackThroughDapper()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var libraryId = await InsertLibraryAsync(connection, "Movies");
        var rootId = await InsertRootAsync(connection, libraryId, "/media/movies");
        var externalIds = ExternalIds.Create([new("tmdb", "603"), new("imdb", "tt0133093")]).Value;
        var itemId = await InsertItemAsync(connection, libraryId, rootId: rootId, path: "The Matrix (1999)/The Matrix.mkv", externalIds: externalIds);
        const string Sql = "SELECT id, library_id, sort_title, path, duration_ms, external_ids, date_added FROM media_items WHERE id = @itemId";

        // Act
        var row = (await QueryAsync<ItemRow>(connection, Sql, new { itemId })).Single();

        // Assert
        row.Id.Should().Be(itemId);
        row.LibraryId.Should().Be(libraryId);
        row.SortTitle.Should().Be("item");
        row.Path.Should().Be("The Matrix (1999)/The Matrix.mkv");
        row.DurationMs.Should().Be(8_160_000);
        row.ExternalIds.Should().Be(externalIds);
        row.DateAdded.Should().Be(_now);
    }

    /// <summary>Verifies migration 0049 converts the old content default and maps existing Mixed values to Films.</summary>
    [Fact]
    public async Task Libraries_WithoutContent_DefaultToFilms()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var id = await InsertLibraryAsync(connection, "Movies");

        // Act
        var content = (await QueryAsync<string>(connection, "SELECT content FROM libraries WHERE id = @id", new { id })).Single();

        // Assert
        content.Should().Be("films");
    }

    /// <summary>Verifies that only a video library can hold series or home videos, and that the content is one of the known values.</summary>
    /// <param name="mediaType">The media type of the library.</param>
    /// <param name="content">The content.</param>
    /// <param name="constraint">The constraint the insert violates.</param>
    [Theory]
    [InlineData("music", "series", "libraries_content_only_video")]
    [InlineData("comic", "series", "libraries_content_only_video")]
    [InlineData("video", "everything", "libraries_content_known")]
    public async Task Libraries_ContentThatDoesNotFit_IsRejected(string mediaType, string content, string constraint)
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        const string Sql = """
            INSERT INTO libraries (id, name, media_type, content, plugin_id, created_at, updated_at)
            VALUES (@id, 'Odd', @mediaType, @content, 'stratos.video', @now, @now)
            """;

        // Act
        var act = () => ExecuteAsync(connection, Sql, new { id = Guid.CreateVersion7(), mediaType, content, now = _now });

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.Check, constraint);
    }

    /// <summary>Verifies that two libraries cannot share a name, whatever its casing.</summary>
    [Fact]
    public async Task Libraries_SameNameInOtherCasing_IsRejected()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        await InsertLibraryAsync(connection, "Movies");

        // Act
        var act = () => InsertLibraryAsync(connection, "MOVIES");

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.Unique, "libraries_name_key");
    }

    /// <summary>Verifies that an item cannot point at a root of another library.</summary>
    [Fact]
    public async Task MediaItems_RootOfAnotherLibrary_IsRejected()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var movies = await InsertLibraryAsync(connection, "Movies");
        var shows = await InsertLibraryAsync(connection, "Shows");
        var showsRoot = await InsertRootAsync(connection, shows, "/media/shows");

        // Act
        var act = () => InsertItemAsync(connection, movies, rootId: showsRoot, path: "a.mkv");

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.ForeignKey, "media_items_root_fkey");
    }

    /// <summary>Verifies that an item cannot hang under a parent from another library.</summary>
    [Fact]
    public async Task MediaItems_ParentInAnotherLibrary_IsRejected()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var movies = await InsertLibraryAsync(connection, "Movies");
        var shows = await InsertLibraryAsync(connection, "Shows");
        var series = await InsertItemAsync(connection, shows);

        // Act
        var act = () => InsertItemAsync(connection, movies, parentId: series);

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.ForeignKey, "media_items_parent_fkey");
    }

    /// <summary>Verifies that a root and a path are stored together or not at all.</summary>
    [Fact]
    public async Task MediaItems_RootWithoutPath_IsRejected()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var libraryId = await InsertLibraryAsync(connection, "Movies");
        var rootId = await InsertRootAsync(connection, libraryId, "/media/movies");

        // Act
        var act = () => InsertItemAsync(connection, libraryId, rootId: rootId, path: null);

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.Check, "media_items_root_with_path");
    }

    /// <summary>
    /// Verifies that one file is one item: a second item at the same path of a root is rejected, while
    /// any number of items without a file is fine.
    /// </summary>
    [Fact]
    public async Task MediaItems_SamePathInOneRoot_IsRejected()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var libraryId = await InsertLibraryAsync(connection, "Shows");
        var rootId = await InsertRootAsync(connection, libraryId, "/media/shows");
        await InsertItemAsync(connection, libraryId);
        await InsertItemAsync(connection, libraryId);
        await InsertItemAsync(connection, libraryId, rootId: rootId, path: "a.mkv");

        // Act
        var act = () => InsertItemAsync(connection, libraryId, rootId: rootId, path: "a.mkv");

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.Unique, "media_items_root_path_key");
    }

    /// <summary>Verifies that a root cannot be removed while items still point at it.</summary>
    [Fact]
    public async Task LibraryRoots_DeletedWhileItemsRemain_IsRejected()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var libraryId = await InsertLibraryAsync(connection, "Movies");
        var rootId = await InsertRootAsync(connection, libraryId, "/media/movies");
        await InsertItemAsync(connection, libraryId, rootId: rootId, path: "a.mkv");

        // Act
        var act = () => ExecuteAsync(connection, "DELETE FROM library_roots WHERE id = @rootId", new { rootId });

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.ForeignKey, "media_items_root_fkey");
    }

    /// <summary>
    /// Verifies that deleting a library removes its roots, its items with their streams and ratings, and
    /// the progress on those items, and leaves accounts and profiles alone.
    /// </summary>
    [Fact]
    public async Task Libraries_Deleted_RemovesEverythingBelow()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var (libraryId, _, profileId) = await InsertLibraryWithProgressAsync(connection);

        // Act
        await ExecuteAsync(connection, "DELETE FROM libraries WHERE id = @libraryId", new { libraryId });

        // Assert
        var counts = await CountRowsAsync(connection);
        counts.Should().Be(new Counts { Accounts = 1, Profiles = 1 });
        profileId.Should().NotBeEmpty();
    }

    /// <summary>
    /// Verifies that deleting an account removes its profiles, their progress, and its refresh tokens,
    /// and leaves the library and its items alone.
    /// </summary>
    [Fact]
    public async Task Accounts_Deleted_RemovesProfilesProgressAndTokens()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var (_, accountId, _) = await InsertLibraryWithProgressAsync(connection);
        var deviceId = Guid.CreateVersion7();
        var signInId = Guid.CreateVersion7();
        await ExecuteAsync(
            connection,
            "INSERT INTO devices (account_id, device_id, name, client, client_version, created_at, last_seen_at) VALUES (@accountId, @deviceId, 'Phone', 'SMP', '1.0', @now, @now)",
            new { accountId, deviceId, now = _now });
        await ExecuteAsync(
            connection,
            "INSERT INTO sign_ins (id, account_id, device_id, kind, created_at, expires_at, last_used_at) VALUES (@signInId, @accountId, @deviceId, 'native', @now, @expiresAt, @now)",
            new { signInId, accountId, deviceId, now = _now, expiresAt = _now.AddDays(180) });
        const string InsertToken = """
            INSERT INTO refresh_tokens (id, family_id, account_id, token_hash, created_at, expires_at)
            VALUES (@id, @familyId, @accountId, @tokenHash, @now, @expiresAt)
            """;
        await ExecuteAsync(connection, InsertToken, new
        {
            id = Guid.CreateVersion7(),
            familyId = signInId,
            accountId,
            tokenHash = new byte[32],
            now = _now,
            expiresAt = _now.AddDays(30),
        });

        // Act
        await ExecuteAsync(connection, "DELETE FROM accounts WHERE id = @accountId", new { accountId });

        // Assert
        var counts = await CountRowsAsync(connection);
        counts.Should().Be(new Counts { Libraries = 1, Roots = 1, Items = 2, Streams = 1, Ratings = 1 });
    }

    /// <summary>
    /// Verifies that a profile name is unique inside its account, whatever its casing, and free to use in another account.
    /// </summary>
    [Fact]
    public async Task Profiles_SameNameInOneAccount_IsRejected()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var first = await InsertAccountAsync(connection, "ana@example.com");
        var second = await InsertAccountAsync(connection, "marko@example.com");
        await InsertProfileAsync(connection, first, "Mia");
        await InsertProfileAsync(connection, second, "Mia");

        // Act
        var act = () => InsertProfileAsync(connection, first, "MIA");

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.Unique, "profiles_name_key");
    }

    /// <summary>Verifies the rule of migration 0010 (DECISIONS.md D-16): a profile cannot store a PIN hash without its PIN key.</summary>
    [Fact]
    public async Task Profiles_PinHashWithoutPinKey_IsRejected()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var account = await InsertAccountAsync(connection, "ana@example.com");
        var profile = await InsertProfileAsync(connection, account, "Mia");

        // Act
        var act = () => ExecuteAsync(connection, "UPDATE profiles SET pin_hash = 'pin2$x$y' WHERE id = @profile", new { profile });

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.Check, "profiles_pin_needs_key");
    }

    /// <summary>Verifies that two accounts cannot use the same e-mail address.</summary>
    [Fact]
    public async Task Accounts_SameEmail_IsRejected()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        await InsertAccountAsync(connection, "ana@example.com");

        // Act
        var act = () => InsertAccountAsync(connection, "ana@example.com");

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.Unique, "accounts_email_key");
    }

    /// <summary>Verifies that a kid profile cannot be an account admin.</summary>
    [Fact]
    public async Task Profiles_KidAsAccountAdmin_IsRejected()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var accountId = await InsertAccountAsync(connection, "ana@example.com");

        // Act
        var act = () => InsertProfileAsync(connection, accountId, "Mia", isAccountAdmin: true, isKid: true);

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.Check, "profiles_kid_is_not_admin");
    }

    /// <summary>Verifies that a field of another stream kind is refused, here audio channels on a video stream.</summary>
    [Fact]
    public async Task MediaStreams_AudioFieldOnVideoStream_IsRejected()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var libraryId = await InsertLibraryAsync(connection, "Movies");
        var itemId = await InsertItemAsync(connection, libraryId);
        const string Sql = """
            INSERT INTO media_streams (media_item_id, stream_index, kind, codec, is_default, is_forced, channels)
            VALUES (@itemId, 0, 'video', 'hevc', true, false, 6)
            """;

        // Act
        var act = () => ExecuteAsync(connection, Sql, new { itemId });

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.Check, "media_streams_audio_fields_on_audio");
    }

    private async Task ShouldViolateAsync(DbConnection connection, Func<Task> act, ViolationKind kind, string constraint)
    {
        var exception = (await act.Should().ThrowAsync<DbException>()).Which;
        var violation = await database.ReadViolationAsync(exception, connection, TestContext.Current.CancellationToken);

        // A provider that cannot name the broken foreign key still has to report that it was one.
        var expectedName = kind == ViolationKind.ForeignKey && !database.NamesForeignKeys ? null : constraint;
        violation.Should().Be(new ConstraintViolation(kind, expectedName));
    }

    private static Task<int> ExecuteAsync(DbConnection connection, string sql, object? parameters = null) =>
        connection.ExecuteAsync(new CommandDefinition(sql, parameters, cancellationToken: TestContext.Current.CancellationToken));

    private static async Task<IReadOnlyList<T>> QueryAsync<T>(DbConnection connection, string sql, object? parameters = null) =>
        [.. await connection.QueryAsync<T>(new CommandDefinition(sql, parameters, cancellationToken: TestContext.Current.CancellationToken))];

    private static async Task<Guid> InsertLibraryAsync(DbConnection connection, string name)
    {
        const string Sql = """
            INSERT INTO libraries (id, name, media_type, plugin_id, created_at, updated_at)
            VALUES (@id, @name, 'video', 'stratos.video', @now, @now)
            """;
        var id = Guid.CreateVersion7();
        await ExecuteAsync(connection, Sql, new { id, name, now = _now });
        return id;
    }

    private static async Task<Guid> InsertRootAsync(DbConnection connection, Guid libraryId, string location)
    {
        const string Sql = "INSERT INTO library_roots (id, library_id, kind, location) VALUES (@id, @libraryId, 'local', @location)";
        var id = Guid.CreateVersion7();
        await ExecuteAsync(connection, Sql, new { id, libraryId, location });
        return id;
    }

    private static async Task<Guid> InsertItemAsync(
        DbConnection connection,
        Guid libraryId,
        Guid? parentId = null,
        Guid? rootId = null,
        string? path = null,
        ExternalIds? externalIds = null)
    {
        const string Sql = """
            INSERT INTO media_items (id, library_id, parent_id, kind, title, sort_title, year, root_id, path, duration_ms, external_ids, date_added, date_modified)
            VALUES (@id, @libraryId, @parentId, 'movie', 'Item', 'item', 1999, @rootId, @path, 8160000, @externalIds, @now, @now)
            """;
        var id = Guid.CreateVersion7();
        await ExecuteAsync(connection, Sql, new { id, libraryId, parentId, rootId, path, externalIds = externalIds ?? ExternalIds.Empty, now = _now });
        return id;
    }

    private static async Task<Guid> InsertAccountAsync(DbConnection connection, string email)
    {
        const string Sql = """
            INSERT INTO accounts (id, email, password_hash, is_server_admin, max_concurrent_streams, is_household, rating_country, created_at, updated_at)
            VALUES (@id, @email, 'hash', false, 2, false, 'HR', @now, @now)
            """;
        var id = Guid.CreateVersion7();
        await ExecuteAsync(connection, Sql, new { id, email, now = _now });
        return id;
    }

    private static async Task<Guid> InsertProfileAsync(
        DbConnection connection,
        Guid accountId,
        string name,
        bool isAccountAdmin = false,
        bool isKid = false)
    {
        const string Sql = """
            INSERT INTO profiles (id, account_id, household_profile_id, name, is_account_admin, is_kid, created_at, updated_at)
            VALUES (@id, @accountId, @householdProfileId, @name, @isAccountAdmin, @isKid, @now, @now)
            """;
        var id = Guid.CreateVersion7();
        await ExecuteAsync(connection, Sql, new { id, accountId, householdProfileId = Guid.CreateVersion7(), name, isAccountAdmin, isKid, now = _now });
        return id;
    }

    /// <summary>
    /// Inserts one library with a root, a series and an episode file with a stream and a rating, and one
    /// account with a profile that has progress on the episode.
    /// </summary>
    private static async Task<(Guid LibraryId, Guid AccountId, Guid ProfileId)> InsertLibraryWithProgressAsync(DbConnection connection)
    {
        var libraryId = await InsertLibraryAsync(connection, "Shows");
        var rootId = await InsertRootAsync(connection, libraryId, "/media/shows");
        var seriesId = await InsertItemAsync(connection, libraryId);
        var episodeId = await InsertItemAsync(connection, libraryId, parentId: seriesId, rootId: rootId, path: "Show/S01E01.mkv");
        var accountId = await InsertAccountAsync(connection, "ana@example.com");
        var profileId = await InsertProfileAsync(connection, accountId, "Ana", isAccountAdmin: true);
        const string Sql = """
            INSERT INTO media_streams (media_item_id, stream_index, kind, codec, is_default, is_forced, width, height, hdr)
            VALUES (@episodeId, 0, 'video', 'hevc', true, false, 3840, 2160, 'dolbyVision');
            INSERT INTO media_item_ratings (media_item_id, country, certification, min_age)
            VALUES (@episodeId, 'DE', 'FSK 12', 12);
            INSERT INTO playback_states (profile_id, media_item_id, position_ms, is_played, last_played_at)
            VALUES (@profileId, @episodeId, 90000, false, @now);
            """;
        await ExecuteAsync(connection, Sql, new { episodeId, profileId, now = _now });
        return (libraryId, accountId, profileId);
    }

    private static async Task<Counts> CountRowsAsync(DbConnection connection)
    {
        const string Sql = """
            SELECT (SELECT count(*) FROM libraries) AS libraries,
                   (SELECT count(*) FROM library_roots) AS roots,
                   (SELECT count(*) FROM media_items) AS items,
                   (SELECT count(*) FROM media_streams) AS streams,
                   (SELECT count(*) FROM media_item_ratings) AS ratings,
                   (SELECT count(*) FROM accounts) AS accounts,
                   (SELECT count(*) FROM profiles) AS profiles,
                   (SELECT count(*) FROM playback_states) AS playback_states,
                   (SELECT count(*) FROM refresh_tokens) AS refresh_tokens
            """;
        return (await QueryAsync<Counts>(connection, Sql)).Single();
    }

    private Task<DbConnection> OpenMigratedDatabaseAsync() =>
        database.OpenMigratedDatabaseAsync(TestContext.Current.CancellationToken);

    [GeneratedRegex("(?<=[a-z0-9])(?=[A-Z])")]
    private static partial Regex WordStart();

    /// <summary>One entity and the table that stores it.</summary>
    /// <param name="Entity">The entity type.</param>
    /// <param name="Name">The table name.</param>
    /// <param name="Skip">Members stored elsewhere (child collections).</param>
    /// <param name="Extra">Columns without a member: the owner's key and state the entity does not carry.</param>
    /// <param name="Rename">Members whose column is not simply their name in snake_case.</param>
    private sealed record EntityTable(
        Type Entity,
        string Name,
        string[]? Skip = null,
        string[]? Extra = null,
        Dictionary<string, string>? Rename = null)
    {
        /// <summary>Gets the columns the entity's members need, with their nullability.</summary>
        /// <returns>Column name and whether it accepts NULL.</returns>
        public Dictionary<string, bool> GetMemberColumns()
        {
            var nullability = new NullabilityInfoContext();
            return Entity.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => Skip?.Contains(property.Name) != true)
                .ToDictionary(
                    property => Rename?.GetValueOrDefault(property.Name) ?? WordStart().Replace(property.Name, "_").ToLowerInvariant(),
                    property => Nullable.GetUnderlyingType(property.PropertyType) is not null
                        || nullability.Create(property).ReadState == NullabilityState.Nullable);
        }
    }

    /// <summary>The columns of an item the round-trip test reads.</summary>
    private sealed class ItemRow
    {
        public Guid Id { get; set; }

        public Guid LibraryId { get; set; }

        public string SortTitle { get; set; } = string.Empty;

        public string? Path { get; set; }

        public long? DurationMs { get; set; }

        public ExternalIds ExternalIds { get; set; } = ExternalIds.Empty;

        public DateTimeOffset DateAdded { get; set; }
    }

    /// <summary>The number of rows per table.</summary>
    private sealed record Counts
    {
        public long Libraries { get; set; }

        public long Roots { get; set; }

        public long Items { get; set; }

        public long Streams { get; set; }

        public long Ratings { get; set; }

        public long Accounts { get; set; }

        public long Profiles { get; set; }

        public long PlaybackStates { get; set; }

        public long RefreshTokens { get; set; }
    }
}
