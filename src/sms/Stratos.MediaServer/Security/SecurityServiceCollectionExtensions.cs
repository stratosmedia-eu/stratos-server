// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.Network;
using Stratos.MediaServer.Plugins;

namespace Stratos.MediaServer.Security;

/// <summary>Registers and applies CORS, HSTS, the HTTPS redirect, basic response headers, and the rate limiter (HOST-05).</summary>
internal static class SecurityServiceCollectionExtensions
{
    private static readonly TimeSpan _window = TimeSpan.FromMinutes(1);

    /// <summary>Registers the security options and the services the middleware needs.</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddStratosSecurity(this IServiceCollection services)
    {
        services.AddOptions<SecurityOptions>().BindConfiguration(SecurityOptions.SectionName).ValidateOnStart();
        services.AddSingleton<IValidateOptions<SecurityOptions>, SecurityOptionsValidator>();

        services.AddOptions<ScannerOptions>().BindConfiguration(ScannerOptions.SectionName).ValidateOnStart();
        services.AddSingleton<IValidateOptions<ScannerOptions>, ScannerOptionsValidator>();
        services.AddSingleton<ScannerSettings>();
        services.AddSingleton<ScannerBlockList>();

        services.AddCors();
        services.AddOptions<CorsOptions>().Configure<IOptions<SecurityOptions>>((cors, security) =>
        {
            if (security.Value.CorsAllowedOrigins is { Length: > 0 } origins)
            {
                cors.AddDefaultPolicy(policy => policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod());
            }
        });

        services.AddHsts(options =>
        {
            options.MaxAge = TimeSpan.FromDays(180);
            options.IncludeSubDomains = false;
            options.Preload = false;

            // The framework's exclusions stay: HSTS for "localhost" would pin every other local web app of that
            // browser to HTTPS.
        });

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                }

                // A caller outside the home network that runs into the limit is blocked for a while (SEC-08.3).
                // Only the sign-in policy: a TV polling its device sign-in (DevicePoll) is no attacker.
                if (context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName == RateLimitPolicies.Auth)
                {
                    context.HttpContext.RequestServices.GetRequiredService<ScannerBlockList>().Flag(context.HttpContext, "signin");
                }

                // No body here: the status-code pages turn the empty 429 into Problem Details.
                return ValueTask.CompletedTask;
            };
        });
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<SecurityOptions>>((limiter, security) =>
        {
            limiter.AddPolicy(RateLimitPolicies.Auth, context => CreateAuthPartition(context, security.Value));
            limiter.AddPolicy(RateLimitPolicies.DevicePoll, context => CreatePartition(context, security.Value.DevicePollPermitPerMinute, security.Value.DevicePollPermitPerMinute));
        });
        return services;
    }

    /// <summary>
    /// Adds the basic response headers and HSTS. It runs before everything else, so that every answer, the 404 of a trap, of a
    /// block and of the administration gate included, carries the same set (SEC-08.1).
    /// </summary>
    /// <param name="app">The application.</param>
    /// <returns><paramref name="app"/>, for chaining.</returns>
    public static WebApplication UseStratosResponseHeaders(this WebApplication app)
    {
        var security = app.Services.GetRequiredService<IOptions<SecurityOptions>>().Value;

        app.Use(async (context, next) =>
        {
            context.Response.OnStarting(static state =>
            {
                var headers = ((HttpContext)state).Response.Headers;
                // Say nothing about the software (SEC-08.1); Kestrel's own Server header is off in StratosHost.
                headers.Remove("Server");
                headers.Remove("X-Powered-By");
                headers.XContentTypeOptions = "nosniff";
                headers["Referrer-Policy"] = "no-referrer";

                // No page of the server may be framed by another site (clickjacking of the admin app, NET1-04). The
                // CSP form is the current one, X-Frame-Options the one older TV browsers know. Nothing else in the
                // CSP: the admin app sets its own policy for what it loads.
                headers.XFrameOptions = "DENY";
                if (!headers.ContainsKey("Content-Security-Policy"))
                {
                    headers.ContentSecurityPolicy = "frame-ancestors 'none'";
                }

                headers["Cross-Origin-Opener-Policy"] = "same-origin";
                return Task.CompletedTask;
            }, context);
            await next(context).ConfigureAwait(false);
        });

        // HSTS is on automatically when the server itself serves HTTPS, and off on plain HTTP (D-40, SECFIX-02); the middleware
        // adds the header to HTTPS responses only, and the framework's exclusions keep it off loopback names. It covers the
        // whole host name, every port (RFC 6797 §8.3): a browser that has it also upgrades the plain-HTTP ports, among them
        // the Jellyfin-compatible one. A reverse proxy that terminates TLS sets its own header.
        if ((security.RedirectToHttps || ServesHttps(app.Configuration)) && !app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        return app;
    }

    /// <summary>
    /// Adds the security middleware: response headers, HTTPS redirect (when configured), HSTS (outside
    /// Development), CORS (when origins are configured), and the rate limiter. Call it after the error handling.
    /// </summary>
    /// <param name="app">The application.</param>
    /// <returns><paramref name="app"/>, for chaining.</returns>
    public static WebApplication UseStratosSecurity(this WebApplication app)
    {
        var security = app.Services.GetRequiredService<IOptions<SecurityOptions>>().Value;

        if (security.RedirectToHttps)
        {
            // Not on a plugin's own port (the Jellyfin-compatible port is plain HTTP by design, D-04).
            var ownPorts = BuiltInPlugins.GetOwnPorts(app.Services.GetRequiredService<PluginCatalog>(), app.Configuration);
            // Nor through a relay tunnel: it is TLS 1.3 end to end already, and the player speaks plain HTTP to the helper (TUNNEL.md 7).
            app.UseWhen(
                context => !ownPorts.Contains(context.Connection.LocalPort) && context.Features.Get<RelayTunnel.TunnelConnectionFeature>() is null,
                branch => branch.UseHttpsRedirection());
        }

        if (security.CorsAllowedOrigins.Length > 0)
        {
            app.UseCors();
        }

        app.UseRequestMediaTypeCheck();
        app.UseRateLimiter();
        return app;
    }

    /// <summary>Tells whether the server itself listens on HTTPS: an <c>https://</c> address in the server URLs or in a Kestrel endpoint.</summary>
    /// <param name="configuration">The host configuration.</param>
    /// <returns><see langword="true"/> when an HTTPS address is configured.</returns>
    internal static bool ServesHttps(IConfiguration configuration) =>
        (configuration[WebHostDefaults.ServerUrlsKey] ?? string.Empty).Contains("https://", StringComparison.OrdinalIgnoreCase)
        || configuration.GetSection("Kestrel:Endpoints").GetChildren()
            .Any(endpoint => (endpoint["Url"] ?? string.Empty).StartsWith("https://", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// One partition per client address (<see cref="RequestOrigin"/>), whatever the headers: a caller cannot get a second
    /// window by adding a forwarding header (SEC-R4, M3). A caller on this machine that did not come through a proxy is
    /// not limited. Behind a trusted proxy each real client has its own partition; a forwarding header from anyone else
    /// changes nothing, so a request with one is limited by its connection's address, even from loopback. A request
    /// through a trusted proxy that names no client shares the proxy's own partition "via|proxy". The limit follows from
    /// the partition alone, so it is the same for every request in it: an address outside the home network, and the
    /// "via" partitions, get the stricter <see cref="SecurityOptions.RemoteAuthPermitPerMinute"/> (NET1-04).
    /// </summary>
    private static RateLimitPartition<string> CreateAuthPartition(HttpContext context, SecurityOptions security) =>
        CreatePartition(context, security.AuthPermitPerMinute, Math.Min(security.RemoteAuthPermitPerMinute, security.AuthPermitPerMinute));

    /// <summary>One partition per client address, as <see cref="CreateAuthPartition"/> describes, with the given limits.</summary>
    /// <param name="context">The request.</param>
    /// <param name="localPermitPerMinute">Requests per minute for an address on the home network.</param>
    /// <param name="remotePermitPerMinute">Requests per minute for any other address and the "via" partitions.</param>
    /// <returns>The partition.</returns>
    private static RateLimitPartition<string> CreatePartition(HttpContext context, int localPermitPerMinute, int remotePermitPerMinute)
    {
        if (RequestOrigin.IsLocalMachine(context))
        {
            return RateLimitPartition.GetNoLimiter("loopback");
        }

        var address = RequestOrigin.GetClientAddress(context);
        var unnamed = context.Features.Get<ProxiedRequestFeature>() is { ClientFound: false };
        var local = !unnamed && address is not null && LocalNetworks.Contains(address);
        var permitPerMinute = local ? localPermitPerMinute : remotePermitPerMinute;
        return RateLimitPartition.GetFixedWindowLimiter(
            (unnamed ? "via|" : string.Empty) + (address?.ToString() ?? "unknown"),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitPerMinute,
                Window = _window,
                QueueLimit = 0,
                AutoReplenishment = true,
            });
    }
}
