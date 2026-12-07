// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Migrations;

namespace Stratos.Plugin.Abstractions.Tests.Migrations;

/// <summary>Tests the plugin migration convention against scripts embedded in this test assembly.</summary>
public sealed class PluginMigrationsTests
{
    private static readonly System.Reflection.Assembly _assembly = typeof(PluginMigrationsTests).Assembly;

    /// <summary>Verifies the names derived from a plugin identifier.</summary>
    [Fact]
    public void Names_ValidId_FollowTheConvention()
    {
        // Act
        var prefix = PluginMigrations.GetTablePrefix("jellyfin_compat");
        var journal = PluginMigrations.GetJournalTable("jellyfin_compat");

        // Assert
        prefix.Should().Be("plugin_jellyfin_compat_");
        journal.Should().Be("plugin_jellyfin_compat_schema_versions");
        journal.Length.Should().BeLessThanOrEqualTo(63, "PostgreSQL truncates longer identifiers");
        PluginMigrations.GetJournalTable(new string('a', PluginDescriptor.MaxIdLength)).Length.Should().BeLessThanOrEqualTo(63);
    }

    /// <summary>Verifies that a string that is not a plugin identifier never becomes part of a table name.</summary>
    /// <param name="pluginId">The invalid identifier.</param>
    [Theory]
    [InlineData("Video")]
    [InlineData("video; DROP TABLE accounts")]
    [InlineData("")]
    public void Names_InvalidId_Throw(string pluginId)
    {
        // Act
        var prefix = () => PluginMigrations.GetTablePrefix(pluginId);
        var journal = () => PluginMigrations.GetJournalTable(pluginId);

        // Assert
        prefix.Should().Throw<ArgumentException>();
        journal.Should().Throw<ArgumentException>();
    }

    /// <summary>Verifies the resource prefix of a provider folder.</summary>
    [Fact]
    public void GetResourcePrefix_Provider_IsAssemblyFolderProvider()
    {
        // Act
        var prefix = PluginMigrations.GetResourcePrefix(_assembly, "postgres");

        // Assert
        prefix.Should().Be("Stratos.Plugin.Abstractions.Tests.migrations.postgres.");
    }

    /// <summary>Verifies that a provider name that could not be a folder of the convention is rejected.</summary>
    /// <param name="providerName">The invalid provider name.</param>
    [Theory]
    [InlineData("Postgres")]
    [InlineData("post.gres")]
    [InlineData("../x")]
    public void GetResourcePrefix_InvalidProvider_Throws(string providerName)
    {
        // Act
        var act = () => PluginMigrations.GetResourcePrefix(_assembly, providerName);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName(nameof(providerName));
    }

    /// <summary>Verifies that the scripts of one provider are found, in name order, and no other provider's.</summary>
    [Fact]
    public void GetScriptNames_ProviderWithScripts_ListsThemInOrder()
    {
        // Act
        var postgres = PluginMigrations.GetScriptNames(_assembly, "postgres");
        var sqlite = PluginMigrations.GetScriptNames(_assembly, "sqlite");

        // Assert
        postgres.Should().Equal(
            "Stratos.Plugin.Abstractions.Tests.migrations.postgres.0001_create_sample_notes.sql",
            "Stratos.Plugin.Abstractions.Tests.migrations.postgres.0002_add_sample_note_color.sql");
        sqlite.Should().Equal("Stratos.Plugin.Abstractions.Tests.migrations.sqlite.0001_create_sample_notes.sql");
    }

    /// <summary>Verifies that a plugin without scripts for a provider yields an empty list, not an error.</summary>
    [Fact]
    public void GetScriptNames_ProviderWithoutScripts_IsEmpty()
    {
        // Act
        var scripts = PluginMigrations.GetScriptNames(_assembly, "mariadb");

        // Assert
        scripts.Should().BeEmpty();
    }
}
