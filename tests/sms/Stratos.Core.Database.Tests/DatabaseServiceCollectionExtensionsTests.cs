// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Stratos.Core.Database.Tests;

/// <summary>Tests how <c>AddStratosDatabase</c> binds the options and picks the database provider.</summary>
public sealed class DatabaseServiceCollectionExtensionsTests
{
    /// <summary>Verifies that the provider named in <c>Database:Provider</c> is registered, whatever its casing.</summary>
    /// <param name="configured">The configured provider name.</param>
    [Theory]
    [InlineData("second")]
    [InlineData("SECOND")]
    [InlineData(" second ")]
    public void AddStratosDatabase_KnownProvider_RegistersOnlyThatProvider(string configured)
    {
        // Arrange
        var registered = new List<string>();
        var first = new DatabaseProviderRegistration("first", _ => registered.Add("first"));
        var second = new DatabaseProviderRegistration("second", _ => registered.Add("second"));

        // Act
        new ServiceCollection().AddStratosDatabase(Configuration(configured, "Host=db"), first, second);

        // Assert
        registered.Should().Equal("second");
    }

    /// <summary>
    /// Verifies that SQLite is chosen when the configuration names no provider, wherever it stands in the
    /// list: a server with no database settings must start (DECISIONS.md D-15).
    /// </summary>
    [Fact]
    public void AddStratosDatabase_NoProviderConfigured_UsesSqlite()
    {
        // Arrange
        var registered = new List<string>();
        var postgres = new DatabaseProviderRegistration("postgres", _ => registered.Add("postgres"));
        var sqlite = new DatabaseProviderRegistration("sqlite", _ => registered.Add("sqlite"));

        // Act
        new ServiceCollection().AddStratosDatabase(Configuration(provider: null, connectionString: null), postgres, sqlite);

        // Assert
        DatabaseOptions.DefaultProvider.Should().Be("sqlite");
        registered.Should().Equal("sqlite");
    }

    /// <summary>
    /// Verifies that the options name the provider that runs, in its own spelling, also when the
    /// configuration names none or uses another casing.
    /// </summary>
    /// <param name="configured">The configured provider name.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("SQLite")]
    public void AddStratosDatabase_DefaultOrOtherCasing_OptionsNameTheRegisteredProvider(string? configured)
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddStratosDatabase(Configuration(configured, "Data Source=stratos.db"), new DatabaseProviderRegistration("sqlite", _ => { }));
        using var provider = services.BuildServiceProvider();

        // Act
        var options = provider.GetRequiredService<IOptions<DatabaseOptions>>().Value;

        // Assert
        options.Provider.Should().Be("sqlite");
    }

    /// <summary>Verifies that an unknown provider name stops the start-up with a message that lists the known ones.</summary>
    [Fact]
    public void AddStratosDatabase_UnknownProvider_Throws()
    {
        // Arrange
        var postgres = new DatabaseProviderRegistration("postgres", _ => { });

        // Act
        var act = () => new ServiceCollection().AddStratosDatabase(Configuration("oracle", "Host=db"), postgres);

        // Assert
        act.Should().Throw<InvalidOperationException>().WithMessage("*'oracle'*postgres*");
    }

    /// <summary>Verifies that the options carry the configured provider and connection string.</summary>
    [Fact]
    public void AddStratosDatabase_ValidConfiguration_BindsTheOptions()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddStratosDatabase(Configuration("postgres", "Host=db"), new DatabaseProviderRegistration("postgres", _ => { }));
        using var provider = services.BuildServiceProvider();

        // Act
        var options = provider.GetRequiredService<IOptions<DatabaseOptions>>().Value;

        // Assert
        options.Provider.Should().Be("postgres");
        options.ConnectionString.Should().Be("Host=db");
    }

    /// <summary>Verifies that a missing connection string is reported when the options are first read.</summary>
    [Fact]
    public void AddStratosDatabase_NoConnectionString_FailsValidation()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddStratosDatabase(Configuration("postgres", connectionString: null), new DatabaseProviderRegistration("postgres", _ => { }));
        using var provider = services.BuildServiceProvider();

        // Act
        var act = () => provider.GetRequiredService<IOptions<DatabaseOptions>>().Value;

        // Assert
        act.Should().Throw<OptionsValidationException>().WithMessage("*Database:ConnectionString*");
    }

    /// <summary>Verifies that registering the database turns on the snake_case column mapping.</summary>
    [Fact]
    public void AddStratosDatabase_Always_MapsSnakeCaseColumns()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddStratosDatabase(Configuration("postgres", "Host=db"), new DatabaseProviderRegistration("postgres", _ => { }));

        // Assert
        DefaultTypeMap.MatchNamesWithUnderscores.Should().BeTrue();
    }

    private static IConfiguration Configuration(string? provider, string? connectionString) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = provider,
                ["Database:ConnectionString"] = connectionString,
            })
            .Build();
}
