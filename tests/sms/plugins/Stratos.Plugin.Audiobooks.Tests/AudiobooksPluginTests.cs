// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using Stratos.Core.Database;
using Stratos.Plugin.Abstractions.Migrations;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Core.Items;
using Stratos.Core.Scanning;
using Stratos.MediaEngine.Inputs;
using Stratos.MediaEngine.Probing;
using Stratos.Plugin.Audiobooks.Data;
using Stratos.Plugin.Audiobooks.Data.Postgres;
using Stratos.Plugin.Audiobooks.Data.Sqlite;
using Stratos.Sdk;
using Stratos.Sdk.Plugins;

namespace Stratos.Plugin.Audiobooks.Tests;

/// <summary>Tests for <see cref="AudiobooksPlugin"/>: its descriptor, registrations, and migrations (ABK-01).</summary>
public sealed class AudiobooksPluginTests
{
    /// <summary>Verifies that the plugin is the domain provider for audiobooks.</summary>
    [Fact]
    public void Descriptor_Default_IsTheAudiobookDomainProvider()
    {
        // Act
        var descriptor = new AudiobooksPlugin().Descriptor;

        // Assert
        descriptor.Id.Should().Be("audiobooks");
        descriptor.Kind.Should().Be(PluginKind.DomainProvider);
        descriptor.MediaType.Should().Be(MediaType.Audiobook);
        PluginMigrations.GetTablePrefix(descriptor.Id).Should().Be("plugin_audiobooks_");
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
        new AudiobooksPlugin().ConfigureServices(services, new ConfigurationBuilder().Build());
        using var built = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

        // Assert
        built.GetRequiredService<IAudiobookStore>().Should().BeOfType<AudiobookStore>();
        built.GetRequiredService<AudiobookSql>().Provider.Should().Be(expected);
    }

    /// <summary>Verifies that the plugin registers one scanner and one resolver, both for audiobooks.</summary>
    [Fact]
    public void ConfigureServices_Default_RegistersScanningForAudiobooks()
    {
        // Arrange
        var services = Host("sqlite");

        // Act
        new AudiobooksPlugin().ConfigureServices(services, new ConfigurationBuilder().Build());
        using var built = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        // Assert
        built.GetServices<IMediaScanner>().Should().ContainSingle().Which.MediaType.Should().Be(MediaType.Audiobook);
        built.GetServices<IItemResolver>().Should().ContainSingle().Which.MediaType.Should().Be(MediaType.Audiobook);
    }

    /// <summary>Verifies that a provider the plugin has no SQL for is refused instead of running the wrong dialect.</summary>
    [Fact]
    public void ForProvider_UnknownProvider_Throws()
    {
        // Act
        var act = () => AudiobookDataServiceCollectionExtensions.ForProvider("mariadb");

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*mariadb*");
    }

    /// <summary>Verifies that both providers embed the same migration scripts, so the host finds and runs them (D-15).</summary>
    [Fact]
    public void Migrations_BothProviders_EmbedTheSameScripts()
    {
        // Arrange
        var assembly = typeof(AudiobooksPlugin).Assembly;

        // Act
        var postgres = PluginMigrations.GetScriptNames(assembly, PostgresAudiobookSql.ProviderName)
            .Select(name => name[PluginMigrations.GetResourcePrefix(assembly, PostgresAudiobookSql.ProviderName).Length..]);
        var sqlite = PluginMigrations.GetScriptNames(assembly, SqliteAudiobookSql.ProviderName)
            .Select(name => name[PluginMigrations.GetResourcePrefix(assembly, SqliteAudiobookSql.ProviderName).Length..]);

        // Assert
        postgres.Should().Contain("0001_create_audiobooks.sql").And.Equal(sqlite);
    }

    /// <summary>Verifies that both dialects define every statement with the same parameters.</summary>
    [Fact]
    public void Statements_BothProviders_UseTheSameParameters()
    {
        // Arrange
        var statements = typeof(AudiobookSql).GetProperties().Where(property => property.PropertyType == typeof(string) && property.Name != nameof(AudiobookSql.Provider));

        // Act
        var differences = statements
            .Where(property => !Parameters(property.GetValue(PostgresAudiobookSql.Instance) as string).SequenceEqual(Parameters(property.GetValue(SqliteAudiobookSql.Instance) as string)))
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
        services.AddSingleton(Substitute.For<IMediaProber>());
        services.AddSingleton(Substitute.For<IMediaInputResolver>());
        services.AddSingleton(Substitute.For<IStorageRootResolver>());
        services.AddSingleton(Substitute.For<IMediaItemRepository>());
        services.AddSingleton(Substitute.For<IScanStore>());
        services.AddSingleton(Substitute.For<IIdGenerator>());
        services.AddSingleton(Substitute.For<IEventPublisher>());
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(Substitute.For<IDbConnectionFactory>());
        services.AddSingleton(Options.Create(new DatabaseOptions { Provider = provider }));
        return services;
    }
}
