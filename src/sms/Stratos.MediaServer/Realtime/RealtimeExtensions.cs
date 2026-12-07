// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;
using Stratos.MediaServer.Scanning;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Realtime;

/// <summary>Registers and maps SignalR.</summary>
internal static class RealtimeExtensions
{
    /// <summary>Registers SignalR with the SDK's JSON conventions.</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddStratosRealtime(this IServiceCollection services)
    {
        services.AddSignalR().AddJsonProtocol(options => StratosJson.Apply(options.PayloadSerializerOptions));
        services.AddScoped<IEventSubscriber<LibraryScanProgressed>, ScanProgressBroadcaster>();
        services.AddScoped<IEventSubscriber<LibraryRootOffline>, RootOfflineLogger>();
        services.AddScoped<IEventSubscriber<ProgressReported>, PlaybackSyncBroadcaster>();
        services.AddSingleton<HubConnectionTracker>();
        services.AddScoped<IEventSubscriber<AccountAccessChanged>, AccountAccessChangedSubscriber>();
        services.AddSingleton<ItemEventBuffer>();
        services.AddScoped<IEventSubscriber<ItemAdded>, ItemAddedSubscriber>();
        services.AddScoped<IEventSubscriber<ItemUpdated>, ItemUpdatedSubscriber>();
        services.AddScoped<IEventSubscriber<ItemRemoved>, ItemRemovedSubscriber>();
        services.AddHostedService<ItemEventFlushService>();
        services.AddSingleton<LibraryChangeSignal>();
        services.AddScoped<IEventSubscriber<LibraryChanged>, LibraryChangeSubscriber>();
        services.AddSingleton<LibraryScanCoordinator>();
        services.AddSingleton<ILibraryScanStarter>(provider => provider.GetRequiredService<LibraryScanCoordinator>());
        services.AddHostedService<LibraryWatchService>();
        return services;
    }

    /// <summary>Maps the hub at <c>/hubs/stratos</c>.</summary>
    /// <param name="app">The route builder of the host.</param>
    /// <returns><paramref name="app"/>, for chaining.</returns>
    public static IEndpointRouteBuilder MapStratosRealtime(this IEndpointRouteBuilder app)
    {
        // A connection ends when its access token expires (15 minutes), so a signed-out or revoked profile does not keep
        // receiving events; the client reconnects with a fresh token and gets its groups anew.
        app.MapHub<StratosHub>(StratosHub.Path, options => options.CloseOnAuthenticationExpiration = true);
        return app;
    }
}
