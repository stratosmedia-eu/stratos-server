// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Stratos.Core.Database;
using Stratos.Plugin.Photos.Data.Postgres;
using Stratos.Plugin.Photos.Data.Sqlite;
using Stratos.Plugin.Photos.Queries;

namespace Stratos.Plugin.Photos.Data;

/// <summary>Registers the photo store and the photos API's reads.</summary>
public static class PhotoDataServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IPhotoStore"/> and <see cref="IPhotoQueries"/> on the server's database, with the statements of the configured provider
    /// (<c>Database:Provider</c>).
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddPhotoData(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(provider => ForProvider(provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.Provider));
        services.TryAddSingleton<IPhotoStore, PhotoStore>();
        services.TryAddSingleton<IPhotoQueries, PhotoQueries>();
        return services;
    }

    /// <summary>Gets the statements of a database provider.</summary>
    /// <param name="provider">The provider name, in any casing.</param>
    /// <returns>The statements.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the photos plugin has no statements for the provider.</exception>
    internal static PhotoSql ForProvider(string? provider) => provider?.Trim().ToUpperInvariant() switch
    {
        "POSTGRES" => PostgresPhotoSql.Instance,
        "SQLITE" or null or "" => SqlitePhotoSql.Instance,
        _ => throw new InvalidOperationException($"The photos plugin has no SQL for the database provider '{provider}'."),
    };
}
