// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Stratos.Core.Database;
using Stratos.Core.Music;
using Stratos.Plugin.Music.Data.Postgres;
using Stratos.Plugin.Music.Data.Sqlite;
using Stratos.Plugin.Music.Analysis;
using Stratos.Plugin.Music.Queries;

namespace Stratos.Plugin.Music.Data;

/// <summary>Registers the music store, the playlist store, and the music API's reads.</summary>
public static class MusicDataServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IMusicStore"/>, <see cref="IPlaylistStore"/>, and <see cref="IMusicQueries"/> on the server's
    /// database, with the statements of the configured provider (<c>Database:Provider</c>).
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddMusicData(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(provider => ForProvider(provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.Provider));
        services.TryAddSingleton<IMusicStore, MusicStore>();
        services.TryAddSingleton(provider => AnalysisSqlFor(provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.Provider));
        services.TryAddSingleton<IAnalysisStore, AnalysisStore>();
        services.TryAddSingleton<IPlaylistStore, PlaylistStore>();
        services.TryAddSingleton(provider => QueriesForProvider(provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.Provider));
        services.TryAddSingleton<IMusicQueries, MusicQueries>();
        services.TryAddSingleton<IMusicCatalogQueries, MusicQueries>();
        return services;
    }

    /// <summary>Gets the read statements of the music API for a database provider.</summary>
    /// <param name="provider">The provider name, in any casing.</param>
    /// <returns>The statements.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the music plugin has no statements for the provider.</exception>
    internal static MusicQuerySql QueriesForProvider(string? provider) =>
        ReferenceEquals(ForProvider(provider), PostgresMusicSql.Instance) ? PostgresMusicQuerySql.Instance : SqliteMusicQuerySql.Instance;

    /// <summary>Gets the statements of a database provider.</summary>
    /// <param name="provider">The provider name, in any casing.</param>
    /// <returns>The statements.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the music plugin has no statements for the provider.</exception>
    internal static AnalysisSql AnalysisSqlFor(string? provider) =>
        ReferenceEquals(ForProvider(provider), PostgresMusicSql.Instance) ? PostgresAnalysisSql.Instance : SqliteAnalysisSql.Instance;

    internal static MusicSql ForProvider(string? provider) => provider?.Trim().ToUpperInvariant() switch
    {
        "POSTGRES" => PostgresMusicSql.Instance,
        "SQLITE" or null or "" => SqliteMusicSql.Instance,
        _ => throw new InvalidOperationException($"The music plugin has no SQL for the database provider '{provider}'."),
    };
}
