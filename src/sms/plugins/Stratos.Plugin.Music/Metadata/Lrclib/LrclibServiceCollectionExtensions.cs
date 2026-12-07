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

using Stratos.Plugin.Music.Metadata.MusicBrainz;

namespace Stratos.Plugin.Music.Metadata.Lrclib;

/// <summary>Registers the LRCLIB client (MUS-05), the same way as the MusicBrainz client.</summary>
internal static class LrclibServiceCollectionExtensions
{
    private const string PipelineName = "stratos-lrclib";

    /// <summary>Registers the client and its HTTP pipeline: the SSRF guard, retries, and one request per interval.</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="configuration">The plugin's configuration section.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddLrclib(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        if (services.Any(descriptor => descriptor.ServiceType == typeof(LrclibClient)))
        {
            return services;
        }

        services.AddOptions<LrclibOptions>().Bind(configuration.GetSection(LrclibOptions.SectionName));
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<LrclibClient>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IOutsideServiceSource, LrclibOutsideService>());
        services
            .AddHttpClient(LrclibClient.HttpClientName, ConfigureClient)
            .ConfigurePrimaryHttpMessageHandler(() => GuardedHttp.CreateHandler(OutboundAddressPolicy.Public))
            .AddResilienceHandler(PipelineName, ConfigurePipeline);
        return services;
    }

    private static void ConfigureClient(IServiceProvider services, HttpClient client)
    {
        var options = services.GetRequiredService<IOptions<LrclibOptions>>().Value;
        if (MusicBrainzClient.TryGetHttpsUri(options.BaseUrl, out var baseAddress))
        {
            client.BaseAddress = baseAddress;
        }

        client.Timeout = Valid(options.TotalTimeout, new LrclibOptions().TotalTimeout) + TimeSpan.FromSeconds(5);
        client.MaxResponseContentBufferSize = 1024 * 1024;
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        // LRCLIB asks for a User-Agent that names the client and where to find it.
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("StratosMediaServer", "0.1"));
        var contact = string.IsNullOrWhiteSpace(options.Contact) ? new LrclibOptions().Contact : options.Contact.Trim();
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue($"( {contact.Replace('(', ' ').Replace(')', ' ')} )"));
    }

    // Outermost first: a ceiling for the whole lookup, retries that honour Retry-After, then the pace, then a limit per attempt.
    private static void ConfigurePipeline(ResiliencePipelineBuilder<HttpResponseMessage> builder, ResilienceHandlerContext context)
    {
        var options = context.ServiceProvider.GetRequiredService<IOptions<LrclibOptions>>().Value;
        var defaults = new LrclibOptions();
        var limiter = new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
        {
            TokenLimit = 1,
            TokensPerPeriod = 1,
            ReplenishmentPeriod = options.MinRequestInterval > TimeSpan.Zero ? options.MinRequestInterval : defaults.MinRequestInterval,
            QueueLimit = 10_000,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            AutoReplenishment = true,
        });
        context.OnPipelineDisposed(limiter.Dispose);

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
