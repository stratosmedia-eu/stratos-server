// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Stratos.Core.Database;
using Stratos.Plugin.Audiobooks.Data.Postgres;
using Stratos.Plugin.Audiobooks.Data.Sqlite;

namespace Stratos.Plugin.Audiobooks.Data;

/// <summary>Registers the audiobook store.</summary>
public static class AudiobookDataServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IAudiobookStore"/> on the server's database, with the statements of the configured provider
    /// (<c>Database:Provider</c>).
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddAudiobookData(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(provider => ForProvider(provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.Provider));
        services.TryAddSingleton<IAudiobookStore, AudiobookStore>();
        return services;
    }

    /// <summary>Gets the statements of a database provider.</summary>
    /// <param name="provider">The provider name, in any casing.</param>
    /// <returns>The statements.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the audiobooks plugin has no statements for the provider.</exception>
    internal static AudiobookSql ForProvider(string? provider) => provider?.Trim().ToUpperInvariant() switch
    {
        "POSTGRES" => PostgresAudiobookSql.Instance,
        "SQLITE" or null or "" => SqliteAudiobookSql.Instance,
        _ => throw new InvalidOperationException($"The audiobooks plugin has no SQL for the database provider '{provider}'."),
    };
}
