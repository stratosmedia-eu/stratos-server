// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

using Stratos.Core.Net;

namespace Stratos.MediaServer.AdminListener;

/// <summary>Registers and applies the administration port (DECISIONS.md D-37, ADMNET-01a).</summary>
internal static class AdminListenerServiceCollectionExtensions
{
    /// <summary>Registers the administration options and the route policy that keeps the ports apart.</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddStratosAdminListener(this IServiceCollection services)
    {
        services.AddOptions<AdminListenerOptions>().BindConfiguration(AdminListenerOptions.SectionName).ValidateOnStart();
        services.AddSingleton<IValidateOptions<AdminListenerOptions>, AdminListenerOptionsValidator>();
        services.TryAddSingleton<IAdminNetworkRule, AdminNetworkRule>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<MatcherPolicy, AdminListenerPolicy>());
        services.AddSingleton<RemoteAdminSwitch>();
        services.AddSingleton<AdminPath>();
        return services;
    }

    /// <summary>
    /// Adds <see cref="AdminListenerGate"/>. Call it right after the trusted proxies, so it sees the real caller and
    /// answers before anything else can.
    /// </summary>
    /// <param name="app">The application.</param>
    /// <returns><paramref name="app"/>, for chaining.</returns>
    /// <exception cref="OptionsValidationException">Thrown when an administration setting is invalid; read here, so the build of the host fails.</exception>
    public static WebApplication UseStratosAdminListener(this WebApplication app)
    {
        _ = app.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value;
        app.UseMiddleware<AdminListenerGate>();
        AdminPortCheck.Register(app);
        return app;
    }

    /// <summary>
    /// Adds <see cref="RemoteAdminCheck"/>. Call it right after authentication and before authorization, so an outside
    /// caller that fails a lock gets 404 instead of the 401 or 403 that would show an administration exists.
    /// </summary>
    /// <param name="app">The application.</param>
    /// <returns><paramref name="app"/>, for chaining.</returns>
    public static WebApplication UseStratosRemoteAdminCheck(this WebApplication app)
    {
        app.UseMiddleware<RemoteAdminCheck>();
        return app;
    }
}
