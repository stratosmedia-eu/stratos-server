// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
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
using Stratos.Plugin.Ebooks.Data;
using Stratos.Plugin.Ebooks.Data.Postgres;
using Stratos.Plugin.Ebooks.Data.Sqlite;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Plugins;

namespace Stratos.Plugin.Ebooks.Tests;

/// <summary>Tests for <see cref="EbooksPlugin"/>: its descriptor, registrations, and migrations (EBK-01).</summary>
public sealed class EbooksPluginTests
{
    /// <summary>Verifies that the plugin is the domain provider for ebooks.</summary>
    [Fact]
    public void Descriptor_Default_IsTheEbookDomainProvider()
    {
        // Act
        var descriptor = new EbooksPlugin().Descriptor;

        // Assert
        descriptor.Id.Should().Be("ebooks");
        descriptor.Kind.Should().Be(PluginKind.DomainProvider);
        descriptor.MediaType.Should().Be(MediaType.Ebook);
        PluginMigrations.GetTablePrefix(descriptor.Id).Should().Be("plugin_ebooks_");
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
        new EbooksPlugin().ConfigureServices(services, new ConfigurationBuilder().Build());
        using var built = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

        // Assert
        built.GetRequiredService<IEbookStore>().Should().BeOfType<EbookStore>();
        built.GetRequiredService<EbookSql>().Provider.Should().Be(expected);
    }

    /// <summary>Verifies that the plugin registers one scanner and one resolver, both for ebooks, and the metadata and cover stages.</summary>
    [Fact]
    public void ConfigureServices_Default_RegistersScanningForEbooks()
    {
        // Arrange
        var services = Host("sqlite");

        // Act
        new EbooksPlugin().ConfigureServices(services, new ConfigurationBuilder().Build());
        using var built = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        // Assert
        built.GetServices<IMediaScanner>().Should().ContainSingle().Which.MediaType.Should().Be(MediaType.Ebook);
        built.GetServices<IItemResolver>().Should().ContainSingle().Which.MediaType.Should().Be(MediaType.Ebook);
        built.GetServices<IEmbeddedImageReader>().Should().ContainSingle().Which.CanRead("a/b.epub").Should().BeTrue();
        using var scope = built.CreateScope();
        scope.ServiceProvider.GetServices<IScanStage>().Select(stage => stage.Phase).Should().Equal(ScanPhase.FetchingMetadata, ScanPhase.FetchingImages);
    }

    /// <summary>Verifies that a provider the plugin has no SQL for is refused instead of running the wrong dialect.</summary>
    [Fact]
    public void ForProvider_UnknownProvider_Throws()
    {
        // Act
        var act = () => EbookDataServiceCollectionExtensions.ForProvider("mariadb");

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*mariadb*");
    }

    /// <summary>Verifies that both providers embed the same migration scripts, so the host finds and runs them (D-15).</summary>
    [Fact]
    public void Migrations_BothProviders_EmbedTheSameScripts()
    {
        // Arrange
        var assembly = typeof(EbooksPlugin).Assembly;

        // Act
        var postgres = PluginMigrations.GetScriptNames(assembly, PostgresEbookSql.ProviderName)
            .Select(name => name[PluginMigrations.GetResourcePrefix(assembly, PostgresEbookSql.ProviderName).Length..]);
        var sqlite = PluginMigrations.GetScriptNames(assembly, SqliteEbookSql.ProviderName)
            .Select(name => name[PluginMigrations.GetResourcePrefix(assembly, SqliteEbookSql.ProviderName).Length..]);

        // Assert
        postgres.Should().Contain("0001_create_ebooks.sql").And.Equal(sqlite);
    }

    /// <summary>Verifies that both dialects define every statement with the same parameters.</summary>
    [Fact]
    public void Statements_BothProviders_UseTheSameParameters()
    {
        // Arrange
        var statements = typeof(EbookSql).GetProperties().Where(property => property.PropertyType == typeof(string) && property.Name != nameof(EbookSql.Provider));

        // Act
        var differences = statements
            .Where(property => !Parameters(property.GetValue(PostgresEbookSql.Instance) as string).SequenceEqual(Parameters(property.GetValue(SqliteEbookSql.Instance) as string)))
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
