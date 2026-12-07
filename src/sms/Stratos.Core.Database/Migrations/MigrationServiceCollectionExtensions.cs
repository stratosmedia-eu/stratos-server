// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Stratos.Core.Database.Migrations;

/// <summary>Registers and starts the database migrations.</summary>
public static class MigrationServiceCollectionExtensions
{
    /// <summary>
    /// Registers the migration runner. <c>AddStratosDatabase</c> calls this; the provider registers its
    /// <see cref="IMigrationProvider"/> itself.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddStratosMigrations(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<IMigrationRunner, MigrationRunner>();
        return services;
    }

    /// <summary>
    /// Adds the migrations of a plugin, to run after the server's own. Call before the host is built.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="source">The plugin's migration source, see <see cref="MigrationSource.ForPlugin"/>.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddPluginMigrations(this IServiceCollection services, MigrationSource source)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(source);

        return services.AddSingleton(source);
    }

    /// <summary>
    /// Applies the pending migrations. The host calls this after building the app and before it starts
    /// listening, and lets the exception stop the process: the server must not run on a half-migrated schema.
    /// </summary>
    /// <param name="services">The built service provider.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The names of the scripts that ran now.</returns>
    /// <exception cref="MigrationFailedException">Thrown when a script fails.</exception>
    public static Task<IReadOnlyList<string>> MigrateStratosDatabaseAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        return services.GetRequiredService<IMigrationRunner>().MigrateAsync(cancellationToken);
    }
}
