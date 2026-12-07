// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Stratos.Core.Audit;
using Stratos.Core.Database;
using Stratos.Core.Database.Migrations;

namespace Stratos.MediaServer.Tests.Health;

/// <summary>
/// Tests the health endpoints against a substituted database: the real providers need a server, and the
/// PostgreSQL integration tests cover the real connection factory (they need Docker).
/// </summary>
public sealed class HealthTests
{
    /// <summary>Verifies that <c>/health/live</c> answers 200 even when the database is down and nothing has migrated.</summary>
    [Fact]
    public async Task Live_DatabaseDown_Returns200()
    {
        // Arrange
        using var host = TestHost.Create();
        host.Builder.Services.AddSingleton(UnreachableDatabase());
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var response = await running.Client.GetAsync("/health/live", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Verifies that <c>/health/ready</c> answers 503 until the migrations have run.</summary>
    [Fact]
    public async Task Ready_BeforeMigrations_Returns503()
    {
        // Arrange
        using var host = TestHost.Create();
        host.Builder.Services.AddSingleton(ReachableDatabase());
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var response = await running.Client.GetAsync("/health/ready", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    /// <summary>Verifies that <c>/health/ready</c> answers 200 once the database is reachable and the migrations are done.</summary>
    [Fact]
    public async Task Ready_AfterMigrations_Returns200()
    {
        // Arrange
        using var host = TestHost.Create();
        host.Builder.Services.AddSingleton(ReachableDatabase());
        host.Builder.Services.AddSingleton(Substitute.For<IMigrationRunner>());

        // The stand-in connection holds no tables: the audit checkpoint signed at server stop (AUD-02) finds an empty trail.
        host.Builder.Services.AddSingleton(Substitute.For<IAuditStore>());
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        await StratosHost.MigrateAsync(running.App, TestContext.Current.CancellationToken);

        // Act
        var response = await running.Client.GetAsync("/health/ready", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Verifies that <c>/health/ready</c> answers 503, without naming the server, when the database is unreachable.</summary>
    [Fact]
    public async Task Ready_DatabaseDown_Returns503WithoutDetails()
    {
        // Arrange
        using var host = TestHost.Create();
        host.Builder.Services.AddSingleton(UnreachableDatabase());
        host.Builder.Services.AddSingleton(Substitute.For<IMigrationRunner>());
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        await StratosHost.MigrateAsync(running.App, TestContext.Current.CancellationToken);

        // Act
        var response = await running.Client.GetAsync("/health/ready", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().NotContain("db.example.invalid");
    }

    /// <summary>Verifies that a failing migration stops <c>MigrateAsync</c> and leaves the server not ready.</summary>
    [Fact]
    public async Task MigrateAsync_RunnerFails_ThrowsAndStaysNotReady()
    {
        // Arrange
        using var host = TestHost.Create();
        var runner = Substitute.For<IMigrationRunner>();
        runner.MigrateAsync(Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyList<string>>>(_ => throw new MigrationFailedException("core", "0002_x.sql", new InvalidOperationException("boom")));
        host.Builder.Services.AddSingleton(ReachableDatabase());
        host.Builder.Services.AddSingleton(runner);
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var act = () => StratosHost.MigrateAsync(running.App, TestContext.Current.CancellationToken);

        // Assert
        await act.Should().ThrowAsync<MigrationFailedException>();
        var response = await running.Client.GetAsync("/health/ready", TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    private static IDbConnectionFactory ReachableDatabase()
    {
        var factory = Substitute.For<IDbConnectionFactory>();
        factory.CreateConnectionAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(Substitute.For<DbConnection>()));
        return factory;
    }

    private static IDbConnectionFactory UnreachableDatabase()
    {
        var factory = Substitute.For<IDbConnectionFactory>();
        factory.CreateConnectionAsync(Arg.Any<CancellationToken>()).Throws(new TestDbException("could not connect to db.example.invalid"));
        return factory;
    }

    private sealed class TestDbException(string message) : DbException(message);
}
