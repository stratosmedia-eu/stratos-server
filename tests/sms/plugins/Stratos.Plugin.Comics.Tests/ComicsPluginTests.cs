// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using Stratos.Core.Collections;
using Stratos.Core.Database;
using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Core.Items;
using Stratos.Core.Items.Images;
using Stratos.Core.Items.Queries;
using Stratos.Core.Scanning;
using Stratos.Core.Storage;
using Stratos.Plugin.Abstractions.Migrations;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Comics.Data;
using Stratos.Plugin.Comics.Data.Postgres;
using Stratos.Plugin.Comics.Data.Sqlite;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Plugins;

namespace Stratos.Plugin.Comics.Tests;

/// <summary>Tests for <see cref="ComicsPlugin"/>: its descriptor, registrations, and migrations (CMX-01).</summary>
public sealed class ComicsPluginTests
{
    /// <summary>Verifies that the plugin is the domain provider for comics.</summary>
    [Fact]
    public void Descriptor_Default_IsTheComicsDomainProvider()
    {
        // Act
        var descriptor = new ComicsPlugin().Descriptor;

        // Assert
        descriptor.Id.Should().Be("comics");
        descriptor.Kind.Should().Be(PluginKind.DomainProvider);
        descriptor.MediaType.Should().Be(MediaType.Comic);
        PluginMigrations.GetTablePrefix(descriptor.Id).Should().Be("plugin_comics_");
    }

    /// <summary>Verifies that the plugin registers the store with the statements of the configured provider.</summary>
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
        new ComicsPlugin().ConfigureServices(services, new ConfigurationBuilder().Build());
        using var built = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

        // Assert
        built.GetRequiredService<IComicStore>().Should().BeOfType<ComicStore>();
        built.GetRequiredService<ComicSql>().Provider.Should().Be(expected);
    }

    /// <summary>Verifies that the plugin registers one scanner and one resolver, both for comics, and the metadata and cover stages.</summary>
    [Fact]
    public void ConfigureServices_Default_RegistersScanningForComics()
    {
        // Arrange
        var services = Host("sqlite");

        // Act
        new ComicsPlugin().ConfigureServices(services, new ConfigurationBuilder().Build());
        using var built = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        // Assert
        built.GetServices<IMediaScanner>().Should().ContainSingle().Which.MediaType.Should().Be(MediaType.Comic);
        built.GetServices<IItemResolver>().Should().ContainSingle().Which.MediaType.Should().Be(MediaType.Comic);
        built.GetServices<IEmbeddedImageReader>().Should().ContainSingle().Which.CanRead("a/b.cbz").Should().BeTrue();
        using var scope = built.CreateScope();
        scope.ServiceProvider.GetServices<IScanStage>().Select(stage => stage.Phase).Should().Equal(ScanPhase.FetchingMetadata, ScanPhase.FetchingImages);
        scope.ServiceProvider.GetServices<ICollectionSource>().Select(source => source.Kind).Should().BeEquivalentTo(CollectionSource.ComicStoryArc, CollectionSource.ComicSeriesGroup);
    }

    /// <summary>Verifies that a provider the plugin has no SQL for is refused instead of running the wrong dialect.</summary>
    [Fact]
    public void ForProvider_UnknownProvider_Throws()
    {
        // Act
        var act = () => ComicDataServiceCollectionExtensions.ForProvider("mariadb");

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*mariadb*");
    }

    /// <summary>Verifies that both providers embed the same migration scripts, so the host finds and runs them (D-15).</summary>
    [Fact]
    public void Migrations_BothProviders_EmbedTheSameScripts()
    {
        // Arrange
        var assembly = typeof(ComicsPlugin).Assembly;

        // Act
        var postgres = PluginMigrations.GetScriptNames(assembly, PostgresComicSql.ProviderName)
            .Select(name => name[PluginMigrations.GetResourcePrefix(assembly, PostgresComicSql.ProviderName).Length..]);
        var sqlite = PluginMigrations.GetScriptNames(assembly, SqliteComicSql.ProviderName)
            .Select(name => name[PluginMigrations.GetResourcePrefix(assembly, SqliteComicSql.ProviderName).Length..]);

        // Assert
        postgres.Should().Contain("0001_create_comics.sql").And.Contain("0002_add_comic_collection_fields.sql").And.Equal(sqlite);
    }

    /// <summary>Verifies that both dialects define every statement with the same parameters.</summary>
    [Fact]
    public void Statements_BothProviders_UseTheSameParameters()
    {
        // Arrange
        var statements = typeof(ComicSql).GetProperties().Where(property => property.PropertyType == typeof(string) && property.Name != nameof(ComicSql.Provider));

        // Act
        var differences = statements
            .Where(property => !Parameters(property.GetValue(PostgresComicSql.Instance) as string).SequenceEqual(Parameters(property.GetValue(SqliteComicSql.Instance) as string)))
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
        services.AddSingleton(Substitute.For<IDbConnectionFactory>());
        services.AddSingleton(Options.Create(new DatabaseOptions { Provider = provider }));
        services.AddSingleton(Substitute.For<IMediaItemRepository>());
        services.AddSingleton(Substitute.For<IItemBrowseQueries>());
        services.AddSingleton(Substitute.For<IItemImageStore>());
        services.AddSingleton(Substitute.For<IImageIngestor>());
        services.AddScoped(_ => Substitute.For<IEventPublisher>());
        services.AddSingleton(Substitute.For<IIdGenerator>());
        services.AddSingleton(Substitute.For<IStorageProvider>());
        services.AddSingleton(Substitute.For<IStorageRootResolver>());
        return services;
    }
}
