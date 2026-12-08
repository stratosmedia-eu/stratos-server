// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using Stratos.Core.Audio;
using Stratos.Core.Database;
using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Core.Items;
using Stratos.Core.Libraries.Queries;
using Stratos.Core.Items.Images;
using Stratos.Core.Music;
using Stratos.Core.Scanning;
using Stratos.Core.Storage;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Plugin.Abstractions.Migrations;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Music.Data;
using Stratos.Plugin.Music.Data.Postgres;
using Stratos.Plugin.Music.Data.Sqlite;
using Stratos.Plugin.Music.Queries;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Plugins;

namespace Stratos.Plugin.Music.Tests;

/// <summary>Tests for <see cref="MusicPlugin"/>: its descriptor, registrations, and migrations (MUS-01).</summary>
public sealed class MusicPluginTests
{
    /// <summary>Verifies that the plugin is the domain provider for music.</summary>
    [Fact]
    public void Descriptor_Default_IsTheMusicDomainProvider()
    {
        // Act
        var descriptor = new MusicPlugin().Descriptor;

        // Assert
        descriptor.Id.Should().Be("music");
        descriptor.Kind.Should().Be(PluginKind.DomainProvider);
        descriptor.MediaType.Should().Be(MediaType.Music);
        descriptor.DisplayName.Should().Be("Music");
    }

    /// <summary>Verifies that the plugin registers the music store with the statements of the configured provider.</summary>
    /// <param name="provider">The configured database provider.</param>
    /// <param name="expected">The provider whose statements the store must use.</param>
    [Theory]
    [InlineData("sqlite", "sqlite")]
    [InlineData("Postgres", "postgres")]
    [InlineData("", "sqlite")]
    public void ConfigureServices_Provider_RegistersStoreWithThatDialect(string provider, string expected)
    {
        // Arrange
        var services = Host(provider);

        // Act
        new MusicPlugin().ConfigureServices(services, new ConfigurationBuilder().Build());
        using var built = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

        // Assert
        built.GetRequiredService<IMusicStore>().Should().BeOfType<MusicStore>();
        built.GetRequiredService<MusicSql>().Provider.Should().Be(expected);
    }

    /// <summary>Verifies that the narrow catalog reads the JSON API needs are registered and served by the music queries.</summary>
    [Fact]
    public void ConfigureServices_Default_RegistersCatalogQueriesForOtherPlugins()
    {
        // Arrange
        var services = Host("sqlite");

        // Act
        new MusicPlugin().ConfigureServices(services, new ConfigurationBuilder().Build());
        using var built = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

        // Assert
        built.GetRequiredService<IMusicCatalogQueries>().Should().BeOfType<MusicQueries>();
    }

    /// <summary>Verifies that the plugin registers its scanner, resolver, the tags, MusicBrainz, lyrics and covers stages, and the embedded cover reader.</summary>
    [Fact]
    public void ConfigureServices_Default_RegistersScanningForMusic()
    {
        // Arrange
        var services = Host("sqlite");

        // Act
        new MusicPlugin().ConfigureServices(services, new ConfigurationBuilder().Build());
        using var built = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = built.CreateScope();

        // Assert
        built.GetServices<IMediaScanner>().Should().ContainSingle().Which.MediaType.Should().Be(MediaType.Music);
        built.GetServices<IItemResolver>().Should().ContainSingle().Which.MediaType.Should().Be(MediaType.Music);
        built.GetServices<IEmbeddedImageReader>().Should().ContainSingle();
        scope.ServiceProvider.GetServices<IScanStage>().Select(stage => stage.Phase).Should().Equal(ScanPhase.FetchingMetadata, ScanPhase.FetchingMetadata, ScanPhase.FetchingMetadata, ScanPhase.FetchingImages);
    }

    /// <summary>Verifies that a provider the plugin has no SQL for is refused instead of running the wrong dialect.</summary>
    [Fact]
    public void ForProvider_UnknownProvider_Throws()
    {
        // Act
        var act = () => MusicDataServiceCollectionExtensions.ForProvider("mariadb");

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*mariadb*");
    }

    // What the host provides to plugins, as substitutes.
    private static ServiceCollection Host(string provider)
    {
        var services = new ServiceCollection();
        services.AddSingleton(Substitute.For<IDbConnectionFactory>());
        services.AddSingleton(Options.Create(new DatabaseOptions { Provider = provider }));
        services.AddSingleton(Substitute.For<IMediaItemRepository>());
        services.AddSingleton(Substitute.For<ILibraryQueries>());
        services.AddSingleton(Substitute.For<IItemImageStore>());
        services.AddSingleton(Substitute.For<IImageIngestor>());
        services.AddSingleton(Substitute.For<IEventPublisher>());
        services.AddSingleton(Substitute.For<IAudioAnalyzer>());
        services.AddSingleton(Substitute.For<IBackgroundJobQueue>());
        services.AddSingleton(Substitute.For<IIdGenerator>());
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(Substitute.For<IStorageProvider>());
        services.AddSingleton(Substitute.For<IStorageRootResolver>());
        return services;
    }

    /// <summary>Verifies that both providers embed the same migration scripts, so the host finds and runs them (D-15).</summary>
    [Fact]
    public void Migrations_BothProviders_EmbedTheSameScripts()
    {
        // Arrange
        var assembly = typeof(MusicPlugin).Assembly;

        // Act
        var postgres = PluginMigrations.GetScriptNames(assembly, PostgresMusicSql.ProviderName)
            .Select(name => name[PluginMigrations.GetResourcePrefix(assembly, PostgresMusicSql.ProviderName).Length..]);
        var sqlite = PluginMigrations.GetScriptNames(assembly, SqliteMusicSql.ProviderName)
            .Select(name => name[PluginMigrations.GetResourcePrefix(assembly, SqliteMusicSql.ProviderName).Length..]);

        // Assert
        postgres.Should().Contain("0001_create_music.sql").And.Equal(sqlite);
    }

    /// <summary>Verifies that both dialects define every statement with the same parameters.</summary>
    [Fact]
    public void Statements_BothProviders_UseTheSameParameters()
    {
        // Arrange
        var statements = typeof(MusicSql).GetProperties().Where(property => property.PropertyType == typeof(string) && property.Name != nameof(MusicSql.Provider));

        // Act
        var differences = statements
            .Where(property => !Parameters((string)property.GetValue(PostgresMusicSql.Instance)!).SequenceEqual(Parameters((string)property.GetValue(SqliteMusicSql.Instance)!)))
            .Select(property => property.Name)
            .ToArray();

        // Assert
        differences.Should().BeEmpty();

        static IEnumerable<string> Parameters(string statement) =>
            System.Text.RegularExpressions.Regex.Matches(statement, @"@\w+").Select(match => match.Value).Distinct().Order(StringComparer.Ordinal);
    }
}
