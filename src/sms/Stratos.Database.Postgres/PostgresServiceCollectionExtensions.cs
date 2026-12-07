// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Npgsql;
using Stratos.Core.Preferences;
using Stratos.Core.Auth.SecondFactors;
using Stratos.Core.Access;
using Stratos.Core.Accounts.Queries;
using Stratos.Core.Accounts;
using Stratos.Core.Apps;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Collections;
using Stratos.Core.Collections.Queries;
using Stratos.Core.Database.Migrations;
using Stratos.Core.Database;
using Stratos.Core.Invites;
using Stratos.Core.Items.Images;
using Stratos.Core.Items.Queries;
using Stratos.Core.Items.Texts;
using Stratos.Core.Items;
using Stratos.Core.Audit;
using Stratos.Core.Jobs;
using Stratos.Core.Jobs.Backfill;
using Stratos.Core.People;
using Stratos.Core.Subtitles;
using Stratos.Database.Postgres.People;
using Stratos.Database.Postgres.Subtitles;
using Stratos.Core.Libraries.Queries;
using Stratos.Core.Libraries;
using Stratos.Core.Playback;
using Stratos.Core.Scanning;
using Stratos.Core.Setup;
using Stratos.Core.Store;
using Stratos.Database.Postgres.Access;
using Stratos.Database.Postgres.Accounts;
using Stratos.Database.Postgres.Apps;
using Stratos.Database.Postgres.Collections;
using Stratos.Database.Postgres.Invites;
using Stratos.Database.Postgres.Items;
using Stratos.Database.Postgres.Jobs;
using Stratos.Database.Postgres.Libraries;
using Stratos.Database.Postgres.Playback;
using Stratos.Database.Postgres.Scanning;
using Stratos.Database.Postgres.Setup;
using Stratos.Database.Postgres.SignIns;
using Stratos.Database.Postgres.Store;
using Stratos.Database.Postgres.TypeHandlers;

namespace Stratos.Database.Postgres;

/// <summary>Registers the PostgreSQL database provider.</summary>
public static class PostgresServiceCollectionExtensions
{
    /// <summary>
    /// Registers the pooled PostgreSQL data source, the connection factory, the repositories and the query
    /// services of <c>Stratos.Core</c>, and sets up Dapper for PostgreSQL.
    /// Needs <see cref="DatabaseOptions"/>; hosts call <c>AddStratosDatabase</c>, which binds them.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddStratosPostgres(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        DapperConventions.Apply();
        PostgresTypeHandlers.Register();

        // One data source per server: it owns the connection pool, and the container disposes it on shutdown.
        services.AddSingleton(provider =>
            NpgsqlDataSource.Create(provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString));
        services.AddSingleton<IDbConnectionFactory, PostgresConnectionFactory>();
        services.AddSingleton<IMigrationProvider, PostgresMigrationProvider>();

        // Stateless: each call opens its own connection, so one instance serves every request.
        services.AddSingleton<ILibraryRepository, LibraryRepository>();
        services.AddSingleton<IMediaItemRepository, MediaItemRepository>();
        services.AddSingleton<IVideoBitrateStore, VideoBitrateStore>();
        services.AddSingleton<IPlaybackStateRepository, PlaybackStateRepository>();
        services.AddSingleton<IPlayActivityStore, PlayActivityStore>();
        services.AddSingleton<Stratos.Core.Metadata.IProviderResponseStore, Metadata.ProviderResponseStore>();
        services.AddSingleton<Stratos.Core.Favorites.IFavoriteRepository, Favorites.FavoriteRepository>();
        services.AddSingleton<Stratos.Core.Migration.Plex.IImportTargetQueries, Migration.ImportTargetQueries>();
        services.AddSingleton<IAccountRepository, AccountRepository>();
        services.AddSingleton<ISetupStore, SetupStore>();
        services.AddSingleton<Stratos.Core.Server.IServerSettingStore, Server.ServerSettingStore>();
        services.AddSingleton<IAccountQueries, AccountQueries>();
        services.AddSingleton<ILibraryAccessStore, LibraryAccessStore>();
        services.AddSingleton<Stratos.Core.RatingGroups.IRatingGroupStore, RatingGroups.RatingGroupStore>();
        services.AddSingleton<ILibraryShareStore, LibraryShareStore>();
        services.AddSingleton<IContentAccessPolicy, ContentAccessPolicy>();
        services.AddSingleton<ISignInStore, SignInStore>();
        services.AddSingleton<IStartProfileTokenStore, StartProfileTokenStore>();
        services.AddSingleton<IInviteStore, InviteStore>();
        services.AddSingleton<ICollectionRepository, CollectionRepository>();
        services.AddSingleton<ICollectionQueries, CollectionQueries>();
        services.AddSingleton<IBackgroundJobStore, BackgroundJobStore>();
        services.AddSingleton<IJobScheduleStore, JobScheduleStore>();
        services.AddSingleton<IAuditStore, Audit.AuditStore>();
        services.AddSingleton<IAuditCheckpointStore, Audit.AuditCheckpointStore>();
        services.AddSingleton<IAnalysisBackfillStore, AnalysisBackfillStore>();
        services.AddSingleton<ICollectionAutomationStore, CollectionAutomationStore>();
        services.AddSingleton<ICollectionPlayQueries, CollectionPlayQueries>();
        services.AddSingleton<IAppQueries, AppQueries>();
        services.AddSingleton<IPackageStoreRepository, PackageStoreRepository>();
        services.AddSingleton<IInstalledPackageQueries, InstalledPackageQueries>();
        services.AddSingleton<ILibraryQueries, LibraryQueries>();
        services.AddSingleton<IMediaItemQueries, MediaItemQueries>();
        services.AddSingleton<IUnratedItemQueries, Items.UnratedItemQueries>();
        services.AddSingleton<IItemBrowseQueries, ItemBrowseQueries>();
        services.AddSingleton<IItemFacetQueries, ItemFacetQueries>();
        services.AddSingleton<IHomeVideoQueries, HomeVideoQueries>();
        services.AddSingleton<IItemImageStore, ItemImageStore>();
        services.AddSingleton<IExternalSubtitleStore, ExternalSubtitleStore>();
        services.AddSingleton<IItemPeopleStore, ItemPeopleStore>();
        services.AddSingleton<Stratos.Core.People.IPersonStore, People.PersonStore>();
        services.AddSingleton<Stratos.Core.Watchlist.IWatchlistStore, Watchlist.WatchlistStore>();
        services.AddSingleton<Stratos.Core.ExternalRatings.IExternalRatingStore, ExternalRatings.ExternalRatingStore>();
        services.AddSingleton<Stratos.Core.ProfileRatings.IProfileRatingRepository, ProfileRatings.ProfileRatingRepository>();
        services.AddSingleton<IItemTextStore, ItemTextStore>();
        services.AddSingleton<IScanStore, ScanStore>();
        services.AddSingleton<Stratos.Core.Items.Tags.IItemFolderTagStore, Items.ItemFolderTagStore>();
        services.AddSingleton<IPreferenceResolver, Preferences.PreferenceResolver>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IPreferenceWriter, Preferences.PreferenceWriter>();
        services.AddSingleton<ISecondFactorStore, SecondFactors.SecondFactorStore>();
        return services;
    }
}
