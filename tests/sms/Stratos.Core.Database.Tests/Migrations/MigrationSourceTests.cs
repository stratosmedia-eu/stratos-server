// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Migrations;

namespace Stratos.Core.Database.Tests.Migrations;

/// <summary>Tests the naming rules of migration sources: the plugin identifier ends up in a table name.</summary>
public sealed class MigrationSourceTests
{
    /// <summary>Verifies that a plugin gets a journal table of its own, named after it.</summary>
    [Fact]
    public void ForPlugin_ValidId_UsesAPluginSpecificJournal()
    {
        // Act
        var source = MigrationSource.ForPlugin("video", typeof(MigrationSourceTests).Assembly, "X.migrations.postgres.");

        // Assert
        source.JournalTable.Should().Be("plugin_video_schema_versions");
        source.Name.Should().Be("video");
    }

    /// <summary>Verifies that an identifier that could not be a plain table-name part is refused.</summary>
    /// <param name="pluginId">The invalid identifier.</param>
    [Theory]
    [InlineData("")]
    [InlineData("Video")]
    [InlineData("1video")]
    [InlineData("vid-eo")]
    [InlineData("video; DROP TABLE accounts")]
    public void ForPlugin_InvalidId_Throws(string pluginId)
    {
        // Act
        var act = () => MigrationSource.ForPlugin(pluginId, typeof(MigrationSourceTests).Assembly, "X.");

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    /// <summary>Verifies that the core journal is separate from any plugin journal.</summary>
    [Fact]
    public void ForCore_Always_UsesTheCoreJournal() =>
        MigrationSource.ForCore(typeof(MigrationSourceTests).Assembly, "X.").JournalTable.Should().Be(MigrationSource.CoreJournalTable);
}
