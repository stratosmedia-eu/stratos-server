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

namespace Stratos.Plugin.Music.Metadata.MusicBrainz;

/// <summary>Registers the MusicBrainz client.</summary>
internal static class MusicBrainzServiceCollectionExtensions
{
    private const string PipelineName = "stratos-musicbrainz";

    /// <summary>Registers the client and its HTTP pipeline: the SSRF guard, retries, and one request per interval.</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="configuration">The plugin's configuration section.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddMusicBrainz(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        if (services.Any(descriptor => descriptor.ServiceType == typeof(MusicBrainzClient)))
        {
            return services;
        }

        services.AddOptions<MusicBrainzOptions>().Bind(configuration.GetSection(MusicBrainzOptions.SectionName));
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<MusicBrainzClient>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IOutsideServiceSource, MusicBrainzOutsideService>());
        services
            .AddHttpClient(MusicBrainzClient.HttpClientName, ConfigureClient)
            .ConfigurePrimaryHttpMessageHandler(() => GuardedHttp.CreateHandler(OutboundAddressPolicy.Public))
            .AddResilienceHandler(PipelineName, ConfigurePipeline);
        return services;
    }

    private static void ConfigureClient(IServiceProvider services, HttpClient client)
    {
        var options = services.GetRequiredService<IOptions<MusicBrainzOptions>>().Value;
        if (MusicBrainzClient.TryGetHttpsUri(options.BaseUrl, out var baseAddress))
        {
            client.BaseAddress = baseAddress;
        }

        client.Timeout = Valid(options.TotalTimeout, new MusicBrainzOptions().TotalTimeout) + TimeSpan.FromSeconds(5);
        client.MaxResponseContentBufferSize = 4 * 1024 * 1024;
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        // MusicBrainz asks for "Application/version ( contact )" and blocks clients without one.
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("StratosMediaServer", "0.1"));
        var contact = string.IsNullOrWhiteSpace(options.Contact) ? new MusicBrainzOptions().Contact : options.Contact.Trim();
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue($"( {contact.Replace('(', ' ').Replace(')', ' ')} )"));
    }

    // Outermost first: a ceiling for the whole lookup, retries that honour Retry-After, then the rate limit (every
    // attempt takes a token, so retries keep the pace too), then a limit per attempt.
    private static void ConfigurePipeline(ResiliencePipelineBuilder<HttpResponseMessage> builder, ResilienceHandlerContext context)
    {
        var options = context.ServiceProvider.GetRequiredService<IOptions<MusicBrainzOptions>>().Value;
        var defaults = new MusicBrainzOptions();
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
