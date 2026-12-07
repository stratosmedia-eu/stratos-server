// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Database.Migrations;

namespace Stratos.Core.Database;

/// <summary>Registers the server's data access.</summary>
public static class DatabaseServiceCollectionExtensions
{
    /// <summary>
    /// Binds <see cref="DatabaseOptions"/> and registers the database provider that <c>Database:Provider</c>
    /// names, or <see cref="DatabaseOptions.DefaultProvider"/> when it names none.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="configuration">The configuration that holds the <c>Database</c> section.</param>
    /// <param name="providers">The providers this host ships with.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <c>Database:Provider</c> names a provider that is not in <paramref name="providers"/>.
    /// </exception>
    public static IServiceCollection AddStratosDatabase(
        this IServiceCollection services,
        IConfiguration configuration,
        params IReadOnlyList<DatabaseProviderRegistration> providers)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(providers);

        var section = configuration.GetSection(DatabaseOptions.SectionName);
        var name = section[nameof(DatabaseOptions.Provider)] is { Length: > 0 } configured
            ? configured.Trim()
            : DatabaseOptions.DefaultProvider;
        var provider = providers.FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException(
                $"Database:Provider is '{name}', but this server only has: {string.Join(", ", providers.Select(candidate => candidate.Name))}.");

        DapperConventions.Apply();
        services.AddOptions<DatabaseOptions>()
            .Bind(section)
            // The options name the provider that runs, also when it is the default or was written in another casing.
            .Configure(options => options.Provider = provider.Name)
            .ValidateOnStart();
        services.AddSingleton<Microsoft.Extensions.Options.IValidateOptions<DatabaseOptions>, DatabaseOptionsValidator>();
        services.AddStratosMigrations();
        provider.Register(services);
        return services;
    }
}
