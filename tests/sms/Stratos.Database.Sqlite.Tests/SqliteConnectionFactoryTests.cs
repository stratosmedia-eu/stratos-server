// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.Core.Database;
using Stratos.Core.Items;

namespace Stratos.Database.Sqlite.Tests;

/// <summary>
/// Tests the SQLite provider against a real database file: the connection factory, the connection
/// settings, and the Dapper setup.
/// </summary>
/// <param name="sqlite">The fixture shared by the test assembly.</param>
public sealed class SqliteConnectionFactoryTests(SqliteFixture sqlite)
{
    /// <summary>Verifies that the factory registered through <c>AddStratosDatabase</c> opens a working connection.</summary>
    [Fact]
    public async Task CreateConnectionAsync_ConfiguredFile_OpensAConnection()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var services = BuildServices(sqlite.CreateDatabase());
        var factory = services.GetRequiredService<IDbConnectionFactory>();

        // Act
        await using var connection = await factory.CreateConnectionAsync(cancellationToken);
        var answer = await connection.ExecuteScalarAsync<int>(new CommandDefinition("SELECT 42", cancellationToken: cancellationToken));

        // Assert
        answer.Should().Be(42);
    }

    /// <summary>Verifies that a canceled token stops the factory from opening a connection.</summary>
    [Fact]
    public async Task CreateConnectionAsync_CanceledToken_Throws()
    {
        // Arrange
        await using var services = BuildServices(sqlite.CreateDatabase());
        var factory = services.GetRequiredService<IDbConnectionFactory>();
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();

        // Act
        var act = () => factory.CreateConnectionAsync(canceled.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    /// <summary>
    /// Verifies the settings every connection gets: foreign keys enforced, the write-ahead log, relaxed
    /// syncing, and the busy timeout.
    /// </summary>
    [Fact]
    public async Task CreateConnectionAsync_AnyConnection_EnforcesForeignKeysAndUsesTheWriteAheadLog()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var services = BuildServices(sqlite.CreateDatabase());
        var factory = services.GetRequiredService<IDbConnectionFactory>();

        // Act
        await using var connection = await factory.CreateConnectionAsync(cancellationToken);
        await using var second = await factory.CreateConnectionAsync(cancellationToken);

        // Assert
        foreach (var each in new[] { connection, second })
        {
            (await each.ExecuteScalarAsync<long>(new CommandDefinition("PRAGMA foreign_keys", cancellationToken: cancellationToken))).Should().Be(1);
            (await each.ExecuteScalarAsync<string>(new CommandDefinition("PRAGMA journal_mode", cancellationToken: cancellationToken))).Should().Be("wal");
            (await each.ExecuteScalarAsync<long>(new CommandDefinition("PRAGMA synchronous", cancellationToken: cancellationToken))).Should().Be(1);
            each.CreateCommand().CommandTimeout.Should().Be(SqliteConnections.BusyTimeoutSeconds);
        }
    }

    /// <summary>Verifies that a busy timeout set in the connection string is kept.</summary>
    [Fact]
    public async Task CreateConnectionAsync_TimeoutInConnectionString_KeepsIt()
    {
        // Arrange
        await using var services = BuildServices($"{sqlite.CreateDatabase()};Default Timeout=5");
        var factory = services.GetRequiredService<IDbConnectionFactory>();

        // Act
        await using var connection = await factory.CreateConnectionAsync(TestContext.Current.CancellationToken);

        // Assert
        connection.CreateCommand().CommandTimeout.Should().Be(5);
    }

    /// <summary>
    /// Verifies the file of the zero-setup install (D-15): it is below the data directory, and the provider
    /// creates its folder, which SQLite itself would not.
    /// </summary>
    [Fact]
    public async Task CreateConnectionAsync_DefaultConnectionString_CreatesTheFileBelowTheDataDirectory()
    {
        // Arrange
        var dataDirectory = Path.Combine(sqlite.Folder, $"data-{Guid.CreateVersion7():N}");
        await using var services = BuildServices(SqliteDatabase.GetDefaultConnectionString(dataDirectory));

        // Act
        await using var connection = await services.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync(TestContext.Current.CancellationToken);

        // Assert
        File.Exists(Path.Combine(dataDirectory, "database", "stratos.db")).Should().BeTrue();
    }

    /// <summary>Verifies that a missing connection string is reported, not guessed around: the host supplies the default file.</summary>
    [Fact]
    public async Task AddStratosDatabase_NoConnectionString_FailsValidation()
    {
        // Arrange
        await using var provider = new ServiceCollection()
            .AddStratosDatabase(new ConfigurationBuilder().Build(), SqliteDatabase.Provider)
            .BuildServiceProvider();

        // Act
        var act = () => provider.GetRequiredService<IOptions<DatabaseOptions>>().Value;

        // Assert
        act.Should().Throw<OptionsValidationException>().WithMessage("*Database:ConnectionString*sqlite*");
    }

    /// <summary>
    /// Verifies that keys, arrays, external IDs, timestamps, and booleans survive a round trip through
    /// SQLite, and that snake_case columns land in PascalCase members.
    /// </summary>
    [Fact]
    public async Task Query_SchemaColumnTypes_RoundTripThroughDapper()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var services = BuildServices(sqlite.CreateDatabase());
        await using var connection = await services.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync(cancellationToken);
        var parameters = new
        {
            Id = Guid.CreateVersion7(),
            ParentId = (Guid?)null,
            Ids = new[] { Guid.CreateVersion7(), Guid.CreateVersion7() },
            Tags = new[] { "4k", "hdr" },
            ExternalIds = ExternalIds.Create([new("tmdb", "603"), new("imdb", "tt0133093")]).Value,
            SeenAt = new DateTimeOffset(2026, 10, 10, 14, 30, 0, TimeSpan.FromHours(2)),
            MissingAt = (DateTimeOffset?)null,
            IsDefault = true,
        };
        const string Sql = """
            SELECT @Id AS id,
                   @ParentId AS parent_id,
                   @Ids AS item_ids,
                   @Tags AS tags,
                   @ExternalIds AS external_ids,
                   @SeenAt AS last_seen_at,
                   @MissingAt AS missing_at,
                   @IsDefault AS is_default,
                   0 AS is_forced,
                   'The Matrix' AS sort_title
            """;

        // Act
        var row = await connection.QuerySingleAsync<Row>(new CommandDefinition(Sql, parameters, cancellationToken: cancellationToken));

        // Assert
        row.Id.Should().Be(parameters.Id);
        row.ParentId.Should().BeNull();
        row.ItemIds.Should().Equal(parameters.Ids);
        row.Tags.Should().Equal("4k", "hdr");
        row.ExternalIds.Should().Be(parameters.ExternalIds);
        row.LastSeenAt.Should().Be(parameters.SeenAt);
        row.LastSeenAt.Offset.Should().Be(TimeSpan.Zero);
        row.MissingAt.Should().BeNull();
        row.IsDefault.Should().BeTrue();
        row.IsForced.Should().BeFalse();
        row.SortTitle.Should().Be("The Matrix");
    }

    /// <summary>Verifies that an empty array and empty external IDs are stored as values, not as NULL.</summary>
    [Fact]
    public async Task Query_EmptyValues_RoundTripThroughDapper()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var services = BuildServices(sqlite.CreateDatabase());
        await using var connection = await services.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync(cancellationToken);
        var parameters = new { Ids = Array.Empty<Guid>(), ExternalIds = ExternalIds.Empty, SeenAt = (DateTimeOffset?)DateTimeOffset.UnixEpoch };
        const string Sql = "SELECT @Ids AS item_ids, @ExternalIds AS external_ids, @SeenAt AS missing_at";

        // Act
        var row = await connection.QuerySingleAsync<Row>(new CommandDefinition(Sql, parameters, cancellationToken: cancellationToken));

        // Assert
        row.ItemIds.Should().BeEmpty();
        row.ExternalIds.Should().Be(ExternalIds.Empty);
        row.MissingAt.Should().Be(DateTimeOffset.UnixEpoch);
    }

    /// <summary>
    /// Verifies the stored form of the types SQLite has no column type for (README.md): what SQL sees is
    /// lower-case UUID text, fixed-width UTC timestamps, JSON text, and 0 or 1.
    /// </summary>
    [Fact]
    public async Task Query_Parameters_AreStoredInTheDocumentedForm()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var services = BuildServices(sqlite.CreateDatabase());
        await using var connection = await services.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync(cancellationToken);
        var parameters = new
        {
            Id = Guid.Parse("0199C5F2-7B1E-7C3A-9F0E-3B2A1C4D5E6F"),
            At = new DateTimeOffset(2026, 10, 10, 14, 30, 0, 123, 456, TimeSpan.FromHours(2)),
            Tags = new[] { "4k", "hdr" },
            ExternalIds = ExternalIds.Create([new("tmdb", "603")]).Value,
            Flag = true,
        };
        const string Sql = """
            SELECT @Id AS id, @At AS at, @Tags AS tags, @ExternalIds AS external_ids, @Flag AS flag,
                   typeof(@Id) || ',' || typeof(@At) || ',' || typeof(@Tags) || ',' || typeof(@ExternalIds) || ',' || typeof(@Flag) AS types,
                   (SELECT group_concat(value, '+') FROM json_each(@Tags)) AS elements
            """;

        // Act
        var row = await connection.QuerySingleAsync<(string Id, string At, string Tags, string ExternalIds, long Flag, string Types, string Elements)>(
            new CommandDefinition(Sql, parameters, cancellationToken: cancellationToken));

        // Assert
        row.Id.Should().Be("0199c5f2-7b1e-7c3a-9f0e-3b2a1c4d5e6f");
        row.At.Should().Be("2026-10-10T12:30:00.123456Z");
        row.Tags.Should().Be("""["4k","hdr"]""");
        row.ExternalIds.Should().Be("""{"tmdb":"603"}""");
        row.Flag.Should().Be(1);
        row.Types.Should().Be("text,text,text,text,integer");
        row.Elements.Should().Be("4k+hdr");
    }

    private static ServiceProvider BuildServices(string connectionString) =>
        new ServiceCollection()
            .AddStratosDatabase(Configuration(connectionString), SqliteDatabase.Provider)
            .BuildServiceProvider();

    private static IConfiguration Configuration(string connectionString) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = SqliteDatabase.ProviderName,
                ["Database:ConnectionString"] = connectionString,
            })
            .Build();

    /// <summary>The shape the round-trip queries are read into.</summary>
    private sealed class Row
    {
        public Guid Id { get; set; }

        public Guid? ParentId { get; set; }

        public Guid[] ItemIds { get; set; } = [];

        public string[] Tags { get; set; } = [];

        public ExternalIds ExternalIds { get; set; } = ExternalIds.Empty;

        public DateTimeOffset LastSeenAt { get; set; }

        public DateTimeOffset? MissingAt { get; set; }

        public bool IsDefault { get; set; }

        public bool IsForced { get; set; }

        public string SortTitle { get; set; } = string.Empty;
    }
}
