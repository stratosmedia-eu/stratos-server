// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection.Extensions;
using Stratos.Core.Database;
using Stratos.Core.Database.Migrations;
using Stratos.Core.Libraries;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Abstractions.Extensions;
using Stratos.Plugin.Abstractions.Migrations;
using Stratos.Sdk.Plugins;

namespace Stratos.MediaServer.Plugins;

/// <summary>The in-process plugin host: registers the services of the enabled plugins.</summary>
internal static class PluginServiceCollectionExtensions
{
    /// <summary>
    /// Decides each plugin's state from the <c>Plugins</c> section and lets the enabled ones register their
    /// services and migrations. A disabled or replaced plugin is never asked to register anything.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="configuration">The server's configuration.</param>
    /// <param name="plugins">The plugins compiled into this server.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    /// <exception cref="PluginConfigurationException">Thrown when the <c>Plugins</c> section cannot be applied.</exception>
    /// <remarks>
    /// The registrations are fixed once the container is built, so a changed <c>Plugins</c> section takes
    /// effect at the next start of the server (D-03).
    /// </remarks>
    public static IServiceCollection AddStratosPlugins(
        this IServiceCollection services,
        IConfiguration configuration,
        IReadOnlyList<IStratosPlugin> plugins)
    {
        var section = configuration.GetSection(PluginCatalog.SectionName);
        var catalog = PluginCatalog.Create(plugins, section);
        var databaseProvider = GetDatabaseProviderName(configuration);

        foreach (var registration in catalog.Plugins.Where(plugin => plugin.State == PluginState.Enabled))
        {
            var id = registration.Descriptor.Id;

            // Only the plugin's own section: the rest of the configuration holds secrets such as the
            // database connection string.
            registration.Plugin.ConfigureServices(services, section.GetSection(id));

            if (PluginMigrations.GetScriptNames(registration.Assembly, databaseProvider).Count > 0)
            {
                services.AddPluginMigrations(MigrationSource.ForPlugin(
                    id,
                    registration.Assembly,
                    PluginMigrations.GetResourcePrefix(registration.Assembly, databaseProvider)));
            }
        }

        services.AddSingleton(catalog);
        services.AddSingleton<PluginListQuery>();
        services.AddSingleton<IDomainProviderCatalog, DomainProviderCatalog>();
        services.TryAdd(ServiceDescriptor.Scoped(typeof(IExtensionProvider<>), typeof(ExtensionProvider<>)));
        return services;
    }

    /// <summary>Gets the name of the database provider in use, which is also its migrations folder in a plugin.</summary>
    private static string GetDatabaseProviderName(IConfiguration configuration)
    {
        var configured = configuration[$"{DatabaseOptions.SectionName}:{nameof(DatabaseOptions.Provider)}"];

        // Provider names are lowercase; the database registration accepts any casing, so this does too.
#pragma warning disable CA1308 // Lowercase is the stored form of a provider name, not a comparison key.
        return string.IsNullOrWhiteSpace(configured) ? DatabaseOptions.DefaultProvider : configured.Trim().ToLowerInvariant();
#pragma warning restore CA1308
    }
}
