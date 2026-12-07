// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Reflection;

namespace Stratos.Plugin.Abstractions.Migrations;

/// <summary>
/// The convention by which a plugin ships its database schema. The server finds the scripts through it and
/// runs them at start, after its own migrations.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>
/// <b>Where.</b> In the plugin project, one folder per database provider:
/// <c>migrations/postgres/</c>, <c>migrations/sqlite/</c>. The folder name is the provider's configuration
/// name (the value of <c>Database:Provider</c>). Every script exists in every provider folder under the
/// same file name (DECISIONS.md D-15).
/// </description></item>
/// <item><description>
/// <b>File names.</b> <c>NNNN_description.sql</c>, numbered from <c>0001</c> per plugin. Scripts run in
/// name order, each in its own transaction, and are forward-only: a script that was released is never edited.
/// </description></item>
/// <item><description>
/// <b>How they ship.</b> As embedded resources, with the project's root namespace equal to its assembly
/// name (the default): <c>&lt;EmbeddedResource Include="migrations\**\*.sql" /&gt;</c>.
/// </description></item>
/// <item><description>
/// <b>Table names.</b> Every table, index, and other object a plugin creates starts with
/// <see cref="GetTablePrefix"/> (<c>plugin_video_</c>). A plugin's scripts touch only its own objects; they
/// may reference the server's tables by foreign key but never alter them.
/// </description></item>
/// <item><description>
/// <b>Journal.</b> The server records the applied scripts of each plugin in a table of its own,
/// <see cref="GetJournalTable"/>.
/// </description></item>
/// </list>
/// </remarks>
public static class PluginMigrations
{
    /// <summary>The name of the folder that holds the per-provider script folders.</summary>
    public const string FolderName = "migrations";

    /// <summary>Gets the prefix of every database object a plugin creates.</summary>
    /// <param name="pluginId">The plugin identifier (<see cref="PluginDescriptor.Id"/>).</param>
    /// <returns>The prefix, for example <c>plugin_video_</c>.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="pluginId"/> is not a valid plugin identifier.</exception>
    public static string GetTablePrefix(string pluginId) => $"plugin_{RequireId(pluginId)}_";

    /// <summary>Gets the name of the table that records which of a plugin's scripts ran.</summary>
    /// <param name="pluginId">The plugin identifier (<see cref="PluginDescriptor.Id"/>).</param>
    /// <returns>The table name, for example <c>plugin_video_schema_versions</c>.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="pluginId"/> is not a valid plugin identifier.</exception>
    public static string GetJournalTable(string pluginId) => $"{GetTablePrefix(pluginId)}schema_versions";

    /// <summary>
    /// Gets the prefix that the embedded resource names of a plugin's scripts for one database provider start with.
    /// </summary>
    /// <param name="pluginAssembly">The plugin's assembly.</param>
    /// <param name="providerName">The configuration name of the database provider (<c>postgres</c>, <c>sqlite</c>).</param>
    /// <returns>The prefix, ending in a dot: <c>Stratos.Plugin.Video.migrations.postgres.</c></returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="providerName"/> is not lowercase ASCII letters and digits.</exception>
    public static string GetResourcePrefix(Assembly pluginAssembly, string providerName)
    {
        ArgumentNullException.ThrowIfNull(pluginAssembly);
        ArgumentException.ThrowIfNullOrEmpty(providerName);
        if (!providerName.All(character => character is (>= 'a' and <= 'z') or (>= '0' and <= '9')))
        {
            throw new ArgumentException("A database provider name is lowercase ASCII letters and digits.", nameof(providerName));
        }

        return $"{pluginAssembly.GetName().Name}.{FolderName}.{providerName}.";
    }

    /// <summary>Lists the scripts a plugin ships for one database provider.</summary>
    /// <param name="pluginAssembly">The plugin's assembly.</param>
    /// <param name="providerName">The configuration name of the database provider.</param>
    /// <returns>
    /// The embedded resource names of the scripts, in the order they run. Empty when the plugin has no
    /// schema for this provider (or none at all).
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="providerName"/> is not lowercase ASCII letters and digits.</exception>
    public static IReadOnlyList<string> GetScriptNames(Assembly pluginAssembly, string providerName)
    {
        var prefix = GetResourcePrefix(pluginAssembly, providerName);
        return
        [
            .. pluginAssembly.GetManifestResourceNames()
                .Where(name => name.StartsWith(prefix, StringComparison.Ordinal) && name.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.Ordinal),
        ];
    }

    private static string RequireId(string pluginId) =>
        PluginDescriptor.IsValidId(pluginId)
            ? pluginId
            : throw new ArgumentException("Not a valid plugin identifier (see PluginDescriptor).", nameof(pluginId));
}
