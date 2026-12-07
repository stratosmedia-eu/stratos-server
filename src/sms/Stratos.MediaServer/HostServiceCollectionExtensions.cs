// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Auth;
using Stratos.Core.Database;
using Stratos.Core.Events;
using Stratos.Core.Net;
using Stratos.Core.Playback;
using Stratos.Core.Plugins;
using Stratos.Core.Scanning;
using Stratos.Core.Server;
using Stratos.Core.Storage;
using Stratos.Core.Store;
using Stratos.Database.Sqlite;
using Stratos.MediaEngine.Ffmpeg;
using Stratos.MediaEngine.Running;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Audio;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Subtitles;
using Stratos.MediaServer.Events;
using Stratos.MediaServer.Health;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Intro;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Identity;
using Stratos.MediaServer.Images;
using Stratos.MediaServer.Jobs;
using Stratos.MediaServer.Localization;
using Stratos.MediaServer.MediaInputs;
using Stratos.MediaServer.Network;
using Stratos.MediaServer.OpenApi;
using Stratos.MediaServer.Plugins;
using Stratos.MediaServer.Realtime;
using Stratos.MediaServer.Scanning;
using Stratos.MediaServer.Security;
using Stratos.MediaServer.ServerInfo;
using Stratos.MediaServer.Setup;
using Stratos.MediaServer.Storage;
using Stratos.MediaServer.Store;
using Stratos.MediaServer.RelayTunnel;
using Stratos.MediaServer.Streaming;
using Stratos.MediaServer.Transcoding;
using Stratos.MediaServer.Trickplay;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer;

/// <summary>Registers the services of the host layer itself.</summary>
internal static class HostServiceCollectionExtensions
{
    /// <summary>
    /// Binds <see cref="StratosOptions"/>, applies the API's JSON conventions, and supplies the host's
    /// implementations of Core interfaces.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="configuration">The configuration that holds the <c>Stratos</c> section.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddStratosHost(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<StratosOptions>()
            .Bind(configuration.GetSection(StratosOptions.SectionName))
            .ValidateOnStart();
        services.AddOptions<ApiVersioningOptions>()
            .Bind(configuration.GetSection(ApiVersioningOptions.SectionName))
            .Validate(ApiVersioningOptions.IsValid, $"{ApiVersioningOptions.SectionName}:RetiredVersions must contain unique vN entries with an ISO sunset date and a later vN successor.")
            .ValidateOnStart();
        services.AddSingleton<StratosOptionsSetup>();
        services.AddSingleton<IPostConfigureOptions<StratosOptions>>(provider => provider.GetRequiredService<StratosOptionsSetup>());
        services.AddSingleton<IValidateOptions<StratosOptions>>(provider => provider.GetRequiredService<StratosOptionsSetup>());

        // The zero-setup install (D-15): SQLite without a connection string keeps its file below the data directory.
        services.AddOptions<DatabaseOptions>()
            .PostConfigure<IOptions<StratosOptions>>((database, stratos) =>
            {
                if (database.Provider == SqliteDatabase.ProviderName && string.IsNullOrWhiteSpace(database.ConnectionString))
                {
                    database.ConnectionString = SqliteDatabase.GetDefaultConnectionString(stratos.Value.DataDir);
                }
            });

        // Read here, not through the options: Core has registered the strict policy already, and this replaces it.
        if (configuration.GetValue<bool>($"{StratosOptions.SectionName}:{nameof(StratosOptions.RelaxedPasswordsForTesting)}"))
        {
            services.Replace(ServiceDescriptor.Singleton(PasswordPolicy.RelaxedForTesting));
        }

        // Read here like the switch above: Core registers the defaults, and the configured values replace them.
        services.Replace(ServiceDescriptor.Singleton(configuration.GetSection(LibraryScanOptions.SectionName).Get<LibraryScanOptions>() ?? new LibraryScanOptions()));
        services.AddSingleton(configuration.GetSection(LibraryScanOptions.SectionName).Get<LibraryWatchOptions>() ?? new LibraryWatchOptions());
        services.Replace(ServiceDescriptor.Singleton(configuration.GetSection(ProgressOptions.SectionName).Get<ProgressOptions>() ?? new ProgressOptions()));
        services.AddSingleton(configuration.GetSection(AppsOptions.SectionName).Get<AppsOptions>() ?? new AppsOptions());
        services.AddSingleton(configuration.GetSection(WebOptions.SectionName).Get<WebOptions>() ?? new WebOptions());
        services.AddSingleton(configuration.GetSection(SetupPageOptions.SectionName).Get<SetupPageOptions>() ?? new SetupPageOptions());
        services.AddSingleton(configuration.GetSection(MdnsOptions.SectionName).Get<MdnsOptions>() ?? new MdnsOptions());
        services.AddHostedService<Discovery.MdnsResponder>();
        var orbit = configuration.GetSection(OrbitOptions.SectionName).Get<OrbitOptions>() ?? new OrbitOptions();
        services.AddSingleton(orbit);
        services.AddSingleton(new StoreSettings(StoreUrls.Parse(orbit.OfficialCatalogUrl)
            ?? throw new InvalidOperationException($"{OrbitOptions.SectionName}:{nameof(OrbitOptions.OfficialCatalogUrl)} is not an https URL.")));
        services
            .AddHttpClient(HttpStoreCatalogSource.HttpClientName, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(30);
                client.MaxResponseContentBufferSize = HttpStoreCatalogSource.MaxCatalogBytes;
                client.DefaultRequestHeaders.UserAgent.ParseAdd("StratosMediaServer/0.1");
            })
            .ConfigurePrimaryHttpMessageHandler(() => GuardedHttp.CreateHandler(OutboundAddressPolicy.Public));
        services.AddSingleton<IStoreCatalogSource, HttpStoreCatalogSource>();
        services.AddSingleton<IOutsideServiceSource, StoreOutsideService>();
        services.AddSingleton<OutsideServicesQuery>();
        services.AddSingleton(configuration.GetSection(StatusOptions.SectionName).Get<StatusOptions>() ?? new StatusOptions());
        services.AddSingleton<Stratos.MediaServer.Status.StatusQuery>();
        services.AddSingleton<Stratos.MediaServer.Status.HealthQuery>();
        services.AddSingleton<Stratos.MediaServer.Status.BandwidthMeter>();
        services.AddSingleton<Stratos.MediaServer.Status.HostResources>();
        services.AddSingleton<Stratos.MediaServer.Status.GpuProbe>();
        services.AddSingleton<Stratos.MediaServer.Status.ResourcesQuery>();
        services.AddSingleton<Stratos.MediaServer.Status.ActivityQuery>();
        services.AddSingleton<CapabilitiesQuery>();
        services.AddSingleton<StoreBrowser>();
        services.AddSingleton<AddThirdPartyStoreHandler>();
        services.Replace(ServiceDescriptor.Singleton(configuration.GetSection(RemoteSignInOptions.SectionName).Get<RemoteSignInOptions>() ?? new RemoteSignInOptions()));

        services.AddSingleton<MessageCatalogue>();
        services.AddSingleton<ErrorLocalizer>();
        services.AddSingleton<IEventFailureLog, LoggerEventFailureLog>();
        services.AddSingleton<IExtensionFailureLog, LoggerExtensionFailureLog>();
        services.AddSingleton<ISignatureVerifier, Ed25519SignatureVerifier>();
        services.AddSingleton<CatalogVerifier>();

        // Request and response bodies follow the SDK's conventions (api-conventions.md): one definition, in StratosJson.
        services.ConfigureHttpJsonOptions(options => StratosJson.Apply(options.SerializerOptions));
        services.AddStratosIdentity();
        services.AddStratosRelayTunnel(configuration);
        services.AddStratosAuthentication();
        services.AddSingleton<IStorageCredentialStore, ProtectedStorageCredentialStore>();
        services.AddSingleton<IStorageRootResolver, StorageRootResolver>();
        services.AddSingleton<IProviderKeyStore, ProtectedProviderKeyStore>();
        services.AddSingleton<IServerDescription, ServerDescription>();
        services.AddSingleton(provider => SourceOffer.Read(typeof(ServerDescription).Assembly, provider.GetRequiredService<IOptions<StratosOptions>>().Value.SourceUrl));
        services.AddSingleton<ServerInfoQuery>();
        services.AddSingleton<SetupCode>();
        services.AddSingleton<SetupLinkAnnouncer>();
        services.AddSingleton<SetupState>();
        services.AddStratosImages();
        services.AddStratosMediaEngine(configuration.GetSection(FfmpegOptions.SectionName).Get<FfmpegOptions>());
        services.AddOptions<FfmpegRunnerOptions>().Bind(configuration.GetSection(FfmpegRunnerOptions.SectionName));
        services.AddOptions<MediaEngineOptions>().Bind(configuration.GetSection(MediaEngineOptions.SectionName));
        services.AddStratosMediaInputs();
        services.AddStratosStreaming();
        services.AddStratosJobs(configuration);
        services.AddStratosTranscodingProbe();
        services.AddStratosTrickplay();
        services.AddStratosIntro(configuration);
        services.AddStratosSubtitleExtraction();
        services.AddSingleton<Libraries.LibraryArtwork>();
        services.AddStratosAudioAnalysis();
        services.AddStratosHealth();
        services.AddStratosRealtime();
        services.AddStratosErrorHandling();
        services.AddStratosSecurity();
        services.AddStratosNetwork();
        services.AddStratosAdminListener();
        services.AddStratosOpenApi();
        return services;
    }
}
