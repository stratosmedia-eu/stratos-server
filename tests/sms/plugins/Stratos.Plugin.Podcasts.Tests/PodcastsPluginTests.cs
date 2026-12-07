// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;
using Stratos.Core.Database;
using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Plugin.Abstractions.Migrations;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Podcasts.Data;
using Stratos.Plugin.Podcasts.Data.Postgres;
using Stratos.Plugin.Podcasts.Data.Sqlite;
using Stratos.Plugin.Podcasts.Refresh;
using Stratos.Sdk;
using Stratos.Sdk.Plugins;

namespace Stratos.Plugin.Podcasts.Tests;

/// <summary>Tests for <see cref="PodcastsPlugin"/>: its descriptor, registrations, settings, and migrations (POD-01).</summary>
public sealed class PodcastsPluginTests
{
    /// <summary>Verifies that the plugin is the domain provider for podcasts.</summary>
    [Fact]
    public void Descriptor_Default_IsThePodcastDomainProvider()
    {
        // Act
        var descriptor = new PodcastsPlugin().Descriptor;

        // Assert
        descriptor.Id.Should().Be("podcasts");
        descriptor.Kind.Should().Be(PluginKind.DomainProvider);
        descriptor.MediaType.Should().Be(MediaType.Podcast);
    }

    /// <summary>Verifies that the plugin registers its store, handlers, scanning that skips every file, and the refresh worker.</summary>
    [Fact]
    public async Task ConfigureServices_Default_RegistersEverything()
    {
        // Arrange
        var services = Host("sqlite");

        // Act
        new PodcastsPlugin().ConfigureServices(services, new ConfigurationBuilder().Build());
        await using var built = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        // Assert
        built.GetRequiredService<IPodcastStore>().Should().BeOfType<PodcastStore>();
        built.GetRequiredService<PodcastSql>().Provider.Should().Be("sqlite");
        await using var scope = built.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<AddPodcastHandler>().Should().NotBeNull();
        built.GetServices<IHostedService>().Should().ContainSingle().Which.Should().BeOfType<PodcastRefreshWorker>();
        var scanner = built.GetServices<IMediaScanner>().Should().ContainSingle().Subject;
        scanner.MediaType.Should().Be(MediaType.Podcast);
        (await scanner.InspectAsync(new ScanEntry("Show/episode.mp3", false), TestContext.Current.CancellationToken)).Should().Be(ScanDecision.Skip);
        (await built.GetServices<IItemResolver>().Single().ResolveAsync(new ScanEntry("episode.mp3", false), TestContext.Current.CancellationToken)).Should().BeNull();
    }

    /// <summary>Verifies that the plugin's section sets the limits and the schedule.</summary>
    [Fact]
    public void ConfigureServices_Section_BindsOptions()
    {
        // Arrange
        var services = Host("postgres");
        var section = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MaxFeedBytes"] = "1048576",
            ["RefreshEnabled"] = "false",
            ["RefreshInterval"] = "02:00:00",
        }).Build();

        // Act
        new PodcastsPlugin().ConfigureServices(services, section);
        using var built = services.BuildServiceProvider();
        var options = built.GetRequiredService<IOptions<PodcastOptions>>().Value;

        // Assert
        options.MaxFeedBytes.Should().Be(1_048_576);
        options.RefreshEnabled.Should().BeFalse();
        options.RefreshInterval.Should().Be(TimeSpan.FromHours(2));
        built.GetRequiredService<PodcastSql>().Provider.Should().Be("postgres");
    }

    /// <summary>Verifies that a provider the plugin has no SQL for is refused instead of running the wrong dialect.</summary>
    [Fact]
    public void ForProvider_UnknownProvider_Throws()
    {
        // Act
        var act = () => PodcastDataServiceCollectionExtensions.ForProvider("mariadb");

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*mariadb*");
    }

    /// <summary>Verifies that both providers embed the same migration scripts (D-15).</summary>
    [Fact]
    public void Migrations_BothProviders_EmbedTheSameScripts()
    {
        // Arrange
        var assembly = typeof(PodcastsPlugin).Assembly;

        // Act
        var postgres = PluginMigrations.GetScriptNames(assembly, PostgresPodcastSql.ProviderName)
            .Select(name => name[PluginMigrations.GetResourcePrefix(assembly, PostgresPodcastSql.ProviderName).Length..]);
        var sqlite = PluginMigrations.GetScriptNames(assembly, SqlitePodcastSql.ProviderName)
            .Select(name => name[PluginMigrations.GetResourcePrefix(assembly, SqlitePodcastSql.ProviderName).Length..]);

        // Assert
        postgres.Should().Contain("0001_create_podcasts.sql").And.Equal(sqlite);
    }

    /// <summary>Verifies that both dialects define every statement with the same parameters.</summary>
    [Fact]
    public void Statements_BothProviders_UseTheSameParameters()
    {
        // Arrange
        var statements = typeof(PodcastSql).GetProperties().Where(property => property.PropertyType == typeof(string) && property.Name != nameof(PodcastSql.Provider)).ToArray();

        // Act
        var differences = statements
            .Where(property => !Parameters(property.GetValue(PostgresPodcastSql.Instance) as string).SequenceEqual(Parameters(property.GetValue(SqlitePodcastSql.Instance) as string)))
            .Select(property => property.Name)
            .ToArray();

        // Assert
        statements.Should().NotBeEmpty();
        differences.Should().BeEmpty();

        static IEnumerable<string> Parameters(string? statement) =>
            System.Text.RegularExpressions.Regex.Matches(statement ?? string.Empty, @"@\w+").Select(match => match.Value).Distinct().Order(StringComparer.Ordinal);
    }

    // What the host provides to plugins, as substitutes.
    private static ServiceCollection Host(string provider)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Substitute.For<IDbConnectionFactory>());
        services.AddSingleton(Options.Create(new DatabaseOptions { Provider = provider }));
        services.AddSingleton(Substitute.For<IMediaItemRepository>());
        services.AddSingleton(Substitute.For<ILibraryRepository>());
        services.AddScoped(_ => Substitute.For<IEventPublisher>());
        services.AddSingleton(Substitute.For<IIdGenerator>());
        return services;
    }
}
