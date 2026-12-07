// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Reflection;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Abstractions.Migrations;

namespace Stratos.Core.Database.Migrations;

/// <summary>
/// One set of embedded migration scripts and the journal table that records which of them ran: the
/// server's own schema, or one plugin's (DECISIONS.md D-15).
/// </summary>
/// <param name="Name">A short name for logs and errors (<c>core</c>, or the plugin identifier).</param>
/// <param name="Assembly">The assembly that embeds the scripts.</param>
/// <param name="ResourcePrefix">
/// The prefix of the embedded resource names, ending in a dot (<c>Stratos.Database.Postgres.migrations.</c>).
/// Every resource that starts with it and ends in <c>.sql</c> is a script.
/// </param>
/// <param name="JournalTable">The table that records the applied scripts of this source.</param>
public sealed record MigrationSource(string Name, Assembly Assembly, string ResourcePrefix, string JournalTable)
{
    /// <summary>The journal table of the server's own migrations.</summary>
    public const string CoreJournalTable = "schema_versions";

    /// <summary>
    /// Creates the source of the server's own migrations.
    /// </summary>
    /// <param name="assembly">The provider assembly that embeds them.</param>
    /// <param name="resourcePrefix">The prefix of the embedded resource names, ending in a dot.</param>
    /// <returns>The source, journaled in <see cref="CoreJournalTable"/>.</returns>
    public static MigrationSource ForCore(Assembly assembly, string resourcePrefix) =>
        new("core", assembly, resourcePrefix, CoreJournalTable);

    /// <summary>
    /// Creates the source of one plugin's migrations for the active provider, with a journal table of its own.
    /// </summary>
    /// <param name="pluginId">The plugin identifier (<see cref="PluginDescriptor.Id"/>).</param>
    /// <param name="assembly">The plugin assembly that embeds the scripts.</param>
    /// <param name="resourcePrefix">
    /// The prefix of the embedded resource names for the active provider, ending in a dot, for example
    /// <c>Stratos.Plugin.Video.migrations.postgres.</c> (see <see cref="PluginMigrations.GetResourcePrefix"/>).
    /// </param>
    /// <returns>The source, journaled in the table <see cref="PluginMigrations.GetJournalTable"/> names.</returns>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="pluginId"/> is not a valid plugin identifier (<see cref="PluginDescriptor.IsValidId"/>).
    /// </exception>
    public static MigrationSource ForPlugin(string pluginId, Assembly assembly, string resourcePrefix)
    {
        ArgumentNullException.ThrowIfNull(pluginId);

        // The identifier ends up in a table name. PluginMigrations refuses one that is not a plain identifier.
        return new(pluginId, assembly, resourcePrefix, PluginMigrations.GetJournalTable(pluginId));
    }
}
