// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Database;
using Stratos.Core.Items;

namespace Stratos.Database.Postgres.Tests;

/// <summary>
/// Tests the PostgreSQL provider against a real server: the connection factory and the Dapper setup.
/// </summary>
/// <param name="postgres">The container shared by the test assembly.</param>
public sealed class PostgresConnectionFactoryTests(PostgresFixture postgres)
{
    /// <summary>Verifies that the factory registered through <c>AddStratosDatabase</c> opens a working connection.</summary>
    [Fact]
    public async Task CreateConnectionAsync_ConfiguredServer_OpensAConnection()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var services = await BuildServicesAsync(cancellationToken);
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
        await using var services = await BuildServicesAsync(TestContext.Current.CancellationToken);
        var factory = services.GetRequiredService<IDbConnectionFactory>();
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();

        // Act
        var act = () => factory.CreateConnectionAsync(canceled.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    /// <summary>
    /// Verifies that arrays, external IDs, and timestamps survive a round trip through PostgreSQL, and that
    /// snake_case columns land in PascalCase members.
    /// </summary>
    [Fact]
    public async Task Query_SchemaColumnTypes_RoundTripThroughDapper()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var services = await BuildServicesAsync(cancellationToken);
        await using var connection = await services.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync(cancellationToken);
        var parameters = new
        {
            Ids = new[] { Guid.CreateVersion7(), Guid.CreateVersion7() },
            Tags = new[] { "4k", "hdr" },
            ExternalIds = ExternalIds.Create([new("tmdb", "603"), new("imdb", "tt0133093")]).Value,
            SeenAt = new DateTimeOffset(2026, 10, 10, 14, 30, 0, TimeSpan.FromHours(2)),
            MissingAt = (DateTimeOffset?)null,
        };
        const string Sql = """
            SELECT @Ids AS item_ids,
                   @Tags AS tags,
                   @ExternalIds AS external_ids,
                   @SeenAt AS last_seen_at,
                   @MissingAt::timestamptz AS missing_at,
                   'The Matrix' AS sort_title
            """;

        // Act
        var row = await connection.QuerySingleAsync<Row>(new CommandDefinition(Sql, parameters, cancellationToken: cancellationToken));

        // Assert
        row.ItemIds.Should().Equal(parameters.Ids);
        row.Tags.Should().Equal("4k", "hdr");
        row.ExternalIds.Should().Be(parameters.ExternalIds);
        row.LastSeenAt.Should().Be(parameters.SeenAt);
        row.LastSeenAt.Offset.Should().Be(TimeSpan.Zero);
        row.MissingAt.Should().BeNull();
        row.SortTitle.Should().Be("The Matrix");
    }

    /// <summary>Verifies that an empty array and empty external IDs are stored as values, not as NULL.</summary>
    [Fact]
    public async Task Query_EmptyValues_RoundTripThroughDapper()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var services = await BuildServicesAsync(cancellationToken);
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

    private async Task<ServiceProvider> BuildServicesAsync(CancellationToken cancellationToken)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = PostgresDatabase.ProviderName,
                ["Database:ConnectionString"] = await postgres.CreateDatabaseAsync(cancellationToken),
            })
            .Build();
        return new ServiceCollection()
            .AddStratosDatabase(configuration, PostgresDatabase.Provider)
            .BuildServiceProvider();
    }

    /// <summary>The shape the round-trip queries are read into.</summary>
    private sealed class Row
    {
        public Guid[] ItemIds { get; set; } = [];

        public string[] Tags { get; set; } = [];

        public ExternalIds ExternalIds { get; set; } = ExternalIds.Empty;

        public DateTimeOffset LastSeenAt { get; set; }

        public DateTimeOffset? MissingAt { get; set; }

        public string SortTitle { get; set; } = string.Empty;
    }
}
