// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.Core.Auth;
using Stratos.Core.Database;
using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Plugins;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.MediaServer.Tests;

/// <summary>Tests the bootstrap of the real host: directories, options, registrations, listening address.</summary>
public sealed class StratosHostTests
{
    /// <summary>Verifies that building the host creates the data, cache, and log directories.</summary>
    [Fact]
    public async Task Build_FirstStart_CreatesTheDirectories()
    {
        // Arrange
        using var host = TestHost.Create();

        // Act
        await using var app = host.Build();

        // Assert
        var options = app.Services.GetRequiredService<IOptions<StratosOptions>>().Value;
        options.DataDir.Should().Be(host.DataDir);
        options.CacheDir.Should().Be(Path.Combine(host.DataDir, "cache"));
        options.LogDir.Should().Be(Path.Combine(host.DataDir, "logs"));
        new[] { options.DataDir, options.CacheDir, options.LogDir }.Should().OnlyContain(directory => Directory.Exists(directory));
    }

    /// <summary>Verifies that explicitly configured cache and log directories are kept, as absolute paths.</summary>
    [Fact]
    public async Task Build_CacheAndLogDirConfigured_UsesThem()
    {
        // Arrange
        using var host = TestHost.Create();
        var cacheDir = Path.Combine(host.DataDir, "elsewhere", "cache");
        var logDir = Path.Combine(host.DataDir, "elsewhere", "logs");
        host.Builder.Configuration["Stratos:CacheDir"] = cacheDir;
        host.Builder.Configuration["Stratos:LogDir"] = logDir;

        // Act
        await using var app = host.Build();

        // Assert
        var options = app.Services.GetRequiredService<IOptions<StratosOptions>>().Value;
        options.CacheDir.Should().Be(cacheDir);
        options.LogDir.Should().Be(logDir);
        Directory.Exists(cacheDir).Should().BeTrue();
        Directory.Exists(logDir).Should().BeTrue();
    }

    /// <summary>Verifies that a port outside the valid range stops the start-up with a message that names the key.</summary>
    [Fact]
    public void Build_InvalidPort_Throws()
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:HttpPort=70000");

        // Act
        var act = host.Build;

        // Assert
        act.Should().Throw<OptionsValidationException>().WithMessage("*Stratos:HttpPort*70000*");
    }

    /// <summary>
    /// Verifies that the server listens on <c>Stratos:HttpPort</c> and on the port of the Jellyfin-compatible API
    /// (while that plugin is enabled) on every interface when no address is configured, and on the administration
    /// port only on loopback and home-network addresses, never on a wildcard (D-37).
    /// </summary>
    /// <param name="portArgument">The command-line argument that sets the port, or empty.</param>
    /// <param name="expectedUrls">The listening address the host ends up with.</param>
    [Theory]
    [InlineData("", "http://*:8790;http://*:8096")]
    [InlineData("--Stratos:HttpPort=9000", "http://*:9000;http://*:8096")]
    [InlineData("--Plugins:jellyfin_compat:HttpPort=9096", "http://*:8790;http://*:9096")]
    [InlineData("--Plugins:jellyfin_compat:Enabled=false", "http://*:8790")]
    public void CreateBuilder_NoUrlsConfigured_ListensOnTheStratosPort(string portArgument, string expectedUrls)
    {
        // Arrange
        string[] args = portArgument.Length == 0 ? [] : [portArgument];

        // Act
        var builder = StratosHost.CreateBuilder(args);

        // Assert
        var expected = expectedUrls.Split(';');
        var urls = builder.Configuration[WebHostDefaults.ServerUrlsKey]!.Split(';');
        urls.Take(expected.Length).Should().Equal(expected);
        urls.Skip(expected.Length).Should().StartWith("http://localhost:8791")
            .And.OnlyContain(url => url.EndsWith(":8791", StringComparison.Ordinal) && !url.Contains('*', StringComparison.Ordinal) && !url.Contains("0.0.0.0", StringComparison.Ordinal) && !url.Contains("[::]", StringComparison.Ordinal));
    }

    /// <summary>Verifies that the server refuses to start with the administration on the media port (D-37).</summary>
    [Fact]
    public void CreateBuilder_AdminPortSameAsMediaPort_IsRefused()
    {
        // Act
        var act = () => StratosHost.CreateBuilder(["--Stratos:Admin:HttpPort=8790"]);

        // Assert
        act.Should().Throw<PluginConfigurationException>().WithMessage("*8790*Stratos:Admin:HttpPort*");
    }

    /// <summary>Verifies that the server refuses to start with one port for both APIs, where the native API would silently disappear.</summary>
    [Fact]
    public void CreateBuilder_SamePortForBothApis_IsRefused()
    {
        // Act
        var act = () => StratosHost.CreateBuilder(["--Stratos:HttpPort=8096"]);

        // Assert
        act.Should().Throw<PluginConfigurationException>().WithMessage("*8096*Plugins:jellyfin_compat:HttpPort*");
    }

    /// <summary>Verifies that an address configured the ASP.NET Core way wins over <c>Stratos:HttpPort</c>.</summary>
    [Fact]
    public void CreateBuilder_UrlsConfigured_KeepsThem()
    {
        // Act
        var builder = StratosHost.CreateBuilder(["--urls=http://127.0.0.1:5123", "--Stratos:HttpPort=9000"]);

        // Assert
        builder.Configuration[WebHostDefaults.ServerUrlsKey].Should().Be("http://127.0.0.1:5123");
    }

    /// <summary>Verifies the Core registrations: system clock, UUIDv7 generator, and a connection factory.</summary>
    [Fact]
    public async Task Build_Services_RegistersClockIdGeneratorAndDatabase()
    {
        // Arrange
        using var host = TestHost.Create();

        // Act
        await using var app = host.Build();

        // Assert
        app.Services.GetRequiredService<TimeProvider>().Should().BeSameAs(TimeProvider.System);
        app.Services.GetRequiredService<IIdGenerator>().Should().BeOfType<UuidV7Generator>();
        app.Services.GetRequiredService<IDbConnectionFactory>().Should().NotBeNull();
    }

    /// <summary>
    /// Verifies the password policy: the strict one by default, the relaxed one only with
    /// <c>Stratos:RelaxedPasswordsForTesting</c> (the owner's test server, 2026-10-16).
    /// </summary>
    [Fact]
    public async Task Build_RelaxedPasswordsForTesting_ReplacesThePolicyOnlyWhenSet()
    {
        // Arrange
        using var strict = TestHost.Create();
        using var relaxed = TestHost.Create("--Stratos:RelaxedPasswordsForTesting=true");

        // Act
        await using var strictApp = strict.Build();
        await using var relaxedApp = relaxed.Build();

        // Assert
        strictApp.Services.GetRequiredService<PasswordPolicy>().Should().BeSameAs(PasswordPolicy.Default);
        relaxedApp.Services.GetRequiredService<PasswordPolicy>().Should().BeSameAs(PasswordPolicy.RelaxedForTesting);
    }

    /// <summary>
    /// Verifies the zero-configuration install (D-15): a server with no database settings runs on SQLite,
    /// with its database file below the data directory.
    /// </summary>
    [Fact]
    public async Task Build_NoDatabaseConfiguration_UsesSqliteInTheDataDirectory()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var app = host.Build();
        var factory = app.Services.GetRequiredService<IDbConnectionFactory>();

        // Act
        await using (var connection = await factory.CreateConnectionAsync(TestContext.Current.CancellationToken))
        {
            connection.State.Should().Be(System.Data.ConnectionState.Open);
        }

        // Assert
        factory.GetType().Assembly.GetName().Name.Should().Be("Stratos.Database.Sqlite");
        File.Exists(Path.Combine(host.DataDir, "database", "stratos.db")).Should().BeTrue();
    }

    /// <summary>
    /// Verifies that the server offers both database providers: asking for one it does not have names SQLite and
    /// PostgreSQL in the error.
    /// </summary>
    /// <remarks>
    /// The test does not build a PostgreSQL host: a provider registers its Dapper type handlers for the whole
    /// process, which would break every SQLite host test that runs afterwards. Choosing the provider is tested in
    /// <c>Stratos.Core.Database.Tests</c>, the PostgreSQL provider itself in its own test project.
    /// </remarks>
    [Fact]
    public void CreateBuilder_UnknownProvider_NamesSqliteAndPostgres()
    {
        // Act
        var create = () => TestHost.Create("--Database:Provider=oracle").Dispose();

        // Assert
        create.Should().Throw<InvalidOperationException>().WithMessage("*'oracle'*sqlite, postgres*");
    }

    /// <summary>Verifies that the event publisher is scoped: one per scope, and not resolvable from the root.</summary>
    [Fact]
    public async Task Build_EventPublisher_IsScoped()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var app = host.Build();

        // Act
        await using var first = app.Services.CreateAsyncScope();
        await using var second = app.Services.CreateAsyncScope();
        var fromRoot = () => app.Services.GetRequiredService<IEventPublisher>();

        // Assert
        first.ServiceProvider.GetRequiredService<IEventPublisher>()
            .Should().BeSameAs(first.ServiceProvider.GetRequiredService<IEventPublisher>())
            .And.NotBeSameAs(second.ServiceProvider.GetRequiredService<IEventPublisher>());
        fromRoot.Should().Throw<InvalidOperationException>("scope validation is on in every environment");
    }

    /// <summary>
    /// Verifies with the real container that subscribers run in registration order and can use services
    /// of the publishing scope (CORE-04 tested the order with a fake provider only).
    /// </summary>
    [Fact]
    public async Task PublishAsync_RealContainer_RunsSubscribersInRegistrationOrderWithScopedServices()
    {
        // Arrange
        using var host = TestHost.Create();
        host.Builder.Services.AddScoped<CallLog>();
        host.Builder.Services.AddScoped<IEventSubscriber<ItemAdded>, FirstSubscriber>();
        host.Builder.Services.AddScoped<IEventSubscriber<ItemRemoved>, OtherEventSubscriber>();
        host.Builder.Services.AddScoped<IEventSubscriber<ItemAdded>, SecondSubscriber>();
        host.Builder.Services.AddScoped<IEventSubscriber<ItemAdded>, ThirdSubscriber>();
        await using var app = host.Build();
        await using var scope = app.Services.CreateAsyncScope();
        var ids = scope.ServiceProvider.GetRequiredService<IIdGenerator>();
        var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var added = new ItemAdded(ids.NewId(), ids.NewId(), ItemKind.Movie, clock.GetUtcNow());

        // Act
        await scope.ServiceProvider.GetRequiredService<IEventPublisher>().PublishAsync(added, TestContext.Current.CancellationToken);

        // Assert
        scope.ServiceProvider.GetRequiredService<CallLog>().Calls.Should().Equal("first", "second", "third");
    }

    /// <summary>Verifies that a failing subscriber is written to the server log and the next one still runs.</summary>
    [Fact]
    public async Task PublishAsync_SubscriberThrows_LogsThroughILoggerAndContinues()
    {
        // Arrange
        using var host = TestHost.Create();
        using var logs = new CollectingLoggerProvider();
        host.Builder.Logging.AddProvider(logs);
        host.Builder.Services.AddScoped<CallLog>();
        host.Builder.Services.AddScoped<IEventSubscriber<ItemAdded>, ThrowingSubscriber>();
        host.Builder.Services.AddScoped<IEventSubscriber<ItemAdded>, SecondSubscriber>();
        await using var app = host.Build();
        await using var scope = app.Services.CreateAsyncScope();
        var added = new ItemAdded(Guid.CreateVersion7(), Guid.CreateVersion7(), ItemKind.Movie, TimeProvider.System.GetUtcNow());

        // Act
        await scope.ServiceProvider.GetRequiredService<IEventPublisher>().PublishAsync(added, TestContext.Current.CancellationToken);

        // Assert
        scope.ServiceProvider.GetRequiredService<CallLog>().Calls.Should().Equal("second");
        // Only this test's subscriber counts: the built-in ones (TRK-02's trickplay queue) also handle ItemAdded and may log
        // their own failure here, because this host has no migrated database.
        var entry = logs.Entries.Should().ContainSingle(log => log.Category == typeof(EventPublisher).FullName
            && log.Message.Contains(nameof(ThrowingSubscriber), StringComparison.Ordinal)).Subject;
        entry.Level.Should().Be(LogLevel.Error);
        entry.Message.Should().Contain(nameof(ItemAdded));
        entry.Exception.Should().BeOfType<InvalidOperationException>();
    }

    /// <summary>Verifies that the API reads and writes JSON with the SDK's conventions.</summary>
    [Fact]
    public async Task Build_HttpJsonOptions_FollowTheSdkConventions()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var app = host.Build();
        var json = app.Services.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
        var root = new LibraryRootDto(StorageKind.Local, "/media");

        // Act
        var written = System.Text.Json.JsonSerializer.Serialize(root, json);

        // Assert
        written.Should().Be(System.Text.Json.JsonSerializer.Serialize(root, Stratos.Sdk.Serialization.StratosJson.Options));
        json.PropertyNameCaseInsensitive.Should().BeFalse();
    }

    /// <summary>Verifies that the host starts, listens, and answers an unknown API route with 404.</summary>
    [Fact]
    public async Task StartAsync_UnknownApiRoute_Returns404()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var app = host.Build();
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

        // Act
        using var response = await client.GetAsync(new Uri("/api/v1/nothing-here", UriKind.Relative), TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    private sealed class CallLog
    {
        public List<string> Calls { get; } = [];
    }

    private abstract class RecordingSubscriber(CallLog log, string name) : IEventSubscriber<ItemAdded>
    {
        public Task HandleAsync(ItemAdded domainEvent, CancellationToken cancellationToken = default)
        {
            log.Calls.Add(name);
            return Task.CompletedTask;
        }
    }

    private sealed class FirstSubscriber(CallLog log) : RecordingSubscriber(log, "first");

    private sealed class SecondSubscriber(CallLog log) : RecordingSubscriber(log, "second");

    private sealed class ThirdSubscriber(CallLog log) : RecordingSubscriber(log, "third");

    private sealed class OtherEventSubscriber(CallLog log) : IEventSubscriber<ItemRemoved>
    {
        public Task HandleAsync(ItemRemoved domainEvent, CancellationToken cancellationToken = default)
        {
            log.Calls.Add("other");
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingSubscriber : IEventSubscriber<ItemAdded>
    {
        public Task HandleAsync(ItemAdded domainEvent, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("boom");
    }
}
