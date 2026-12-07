// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net.Http.Headers;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;
using Stratos.Core.Net;
using Stratos.Plugin.Abstractions.Metadata;

namespace Stratos.Plugin.Video.Metadata.Tmdb;

/// <summary>Registers the TMDb metadata provider and the HTTP client it uses.</summary>
internal static class TmdbServiceCollectionExtensions
{
    private const string PipelineName = "stratos-tmdb";

    /// <summary>Registers the provider, its settings, its cache, and the resilient HTTP client.</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="configuration">The Video plugin's own configuration section; the settings are its <c>Tmdb</c> child.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    /// <remarks>
    /// Registrations only, no work, and no request: a server without a key never contacts TMDb. The client
    /// connects through the SSRF guard with <see cref="OutboundAddressPolicy.Public"/>, so a configured
    /// <c>BaseUrl</c> that resolves to a private or loopback address is refused (SEC-03.2).
    /// </remarks>
    public static IServiceCollection AddTmdbMetadata(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(TmdbClient)))
        {
            return services;
        }

        services.AddOptions<TmdbOptions>().Bind(configuration.GetSection(TmdbOptions.SectionName));
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<TmdbClient>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IOutsideServiceSource, TmdbOutsideService>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IProviderKeySettings, TmdbKeySettings>());
        services.TryAddScoped<VideoMetadataEnrichment>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IMetadataProvider, TmdbMetadataProvider>());

        services
            .AddHttpClient(TmdbClient.HttpClientName, ConfigureClient)
            .ConfigurePrimaryHttpMessageHandler(() => GuardedHttp.CreateHandler(OutboundAddressPolicy.Public))
            .AddResilienceHandler(PipelineName, ConfigurePipeline);
        return services;
    }

    private static void ConfigureClient(IServiceProvider services, HttpClient client)
    {
        var options = services.GetRequiredService<IOptions<TmdbOptions>>().Value;
        if (TmdbClient.TryGetHttpsUri(options.BaseUrl, out var baseAddress))
        {
            client.BaseAddress = baseAddress;
        }

        // The resilience handler owns the time limits; this one only backs it up.
        client.Timeout = Valid(options.TotalTimeout, new TmdbOptions().TotalTimeout) + TimeSpan.FromSeconds(5);
        client.MaxResponseContentBufferSize = 8 * 1024 * 1024;
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("StratosMediaServer", "0.1"));
    }

    // Outermost first: a ceiling for the whole lookup (a long Retry-After included), then retries with
    // exponential backoff that honour Retry-After, then the rate limit (every attempt takes a token), then
    // a limit per attempt.
    private static void ConfigurePipeline(ResiliencePipelineBuilder<HttpResponseMessage> builder, ResilienceHandlerContext context)
    {
        var options = context.ServiceProvider.GetRequiredService<IOptions<TmdbOptions>>().Value;
        var perSecond = Math.Max(1, options.RequestsPerSecond);
        var limiter = new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
        {
            TokenLimit = perSecond,
            TokensPerPeriod = perSecond,
            ReplenishmentPeriod = TimeSpan.FromSeconds(1),
            QueueLimit = 10_000,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            AutoReplenishment = true,
        });
        context.OnPipelineDisposed(limiter.Dispose);

        // Values the pipeline would refuse (a zero timeout, a negative delay) are replaced by the defaults,
        // so that a typo in the configuration cannot make every lookup throw.
        var defaults = new TmdbOptions();
        builder.AddTimeout(Valid(options.TotalTimeout, defaults.TotalTimeout));
        if (options.MaxRetries > 0)
        {
            builder.AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = Math.Min(options.MaxRetries, 10),
                Delay = options.RetryBaseDelay < TimeSpan.Zero ? defaults.RetryBaseDelay : options.RetryBaseDelay,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                ShouldRetryAfterHeader = true,
            });
        }

        builder
            .AddRateLimiter(limiter)
            .AddTimeout(Valid(options.RequestTimeout, defaults.RequestTimeout));
    }

    private static TimeSpan Valid(TimeSpan value, TimeSpan fallback) =>
        value > TimeSpan.Zero && value <= TimeSpan.FromHours(1) ? value : fallback;
}
