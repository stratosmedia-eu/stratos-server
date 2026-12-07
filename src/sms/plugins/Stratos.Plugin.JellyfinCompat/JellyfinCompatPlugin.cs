// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.JellyfinCompat.Auth;
using Stratos.Plugin.JellyfinCompat.Browsing;
using Stratos.Plugin.JellyfinCompat.Discovery;
using Stratos.Plugin.JellyfinCompat.Endpoints;
using Stratos.Sdk.Plugins;

namespace Stratos.Plugin.JellyfinCompat;

/// <summary>
/// The built-in plugin that lets Jellyfin clients use this server: it translates between Jellyfin's API and
/// the Stratos core and adds nothing to the core (DECISIONS.md D-04).
/// </summary>
/// <remarks>
/// The routes are mapped by <see cref="Endpoints.JellyfinCompatEndpoints.MapJellyfinCompat"/>, which the
/// host calls for an enabled plugin. They answer on the plugin's own port only
/// (<see cref="JellyfinCompatOptions.HttpPort"/>). Switching the plugin off removes every one of them.
/// </remarks>
public sealed class JellyfinCompatPlugin : IStratosPlugin
{
    /// <summary>The plugin identifier; also the name of its configuration section.</summary>
    public const string PluginId = "jellyfin_compat";

    /// <inheritdoc/>
    public PluginDescriptor Descriptor { get; } = new(PluginId, "Jellyfin-compatible API", "0.1.0", PluginKind.Extension);

    /// <inheritdoc/>
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<JellyfinCompatOptions>()
            .Bind(configuration)
            .Validate(
                options => options.IsValid(),
                $"Plugins:{PluginId}: ProductName must not be empty, HttpPort must be between 1 and 65535, PublishedUrl must be an absolute http(s) address without credentials, and Discovery:Port must be between 0 and 65535.")
            .ValidateOnStart();

        // Keeps the two APIs apart: compat routes on the compat port, everything else everywhere else.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<MatcherPolicy, CompatPortPolicy>());

        // The scheme of the compat routes only (D-04): the native API keeps its default scheme and never reads these tokens.
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, CompatAuthenticationHandler>(CompatAuthenticationHandler.SchemeName, configureOptions: null);
        services.Configure<AuthorizationOptions>(authorization => authorization.AddPolicy(
            CompatAuthenticationHandler.Policy,
            policy => policy.AddAuthenticationSchemes(CompatAuthenticationHandler.SchemeName).RequireAuthenticatedUser()));

        // The rate-limit policy of the webOS probe report (TVW-S0); the host's limiter applies it only when the probe is on.
        services.Configure<RateLimiterOptions>(WebOsProbeEndpoints.ConfigureRateLimit);

        // Collections as BoxSets (COLL-04).
        services.TryAddScoped<CollectionBrowser>();

        services.AddSingleton<DiscoveryResponder>();
        services.AddHostedService(provider => provider.GetRequiredService<DiscoveryResponder>());
    }
}
