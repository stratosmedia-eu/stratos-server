// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Microsoft.Extensions.Options;
using Stratos.Core.Net;
using Stratos.Core.Results;
using Stratos.Sdk.Podcasts;

namespace Stratos.Plugin.Podcasts.Discovery;

/// <summary>Searches Apple's public podcast directory through guarded HTTP; no feed or artwork is fetched.</summary>
/// <param name="http">The guarded named HTTP client factory.</param>
/// <param name="options">Admin consent to the outside service.</param>
/// <param name="time">The clock for the server-wide request budget and short memory cache.</param>
public sealed class PodcastDiscoveryService(IHttpClientFactory http, IOptions<PodcastDiscoveryOptions> options, TimeProvider time) : IDisposable
{
    /// <summary>The guarded HTTP client's registration name.</summary>
    public const string HttpClientName = "stratos-podcast-discovery";
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<(string, int), (DateTimeOffset At, PodcastDiscoveryResponse Response)> _cache = [];
    private DateTimeOffset _nextRequest;

    /// <summary>Searches the directory, with at most 20 uncached requests per minute server-wide.</summary>
    /// <param name="request">The query and maximum number of matches.</param>
    /// <param name="cancellationToken">Token to cancel waiting or the network call.</param>
    /// <returns>Matches, or a validation, consent, rate-limit or availability error.</returns>
    public async Task<Result<PodcastDiscoveryResponse>> SearchAsync(PodcastDiscoveryRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Query) || request.Query.Length > 200 || request.Limit is < 1 or > 100
            || request.Query.Any(char.IsControl))
        {
            return PodcastDiscoveryErrors.Invalid;
        }

        if (!options.Value.Enabled)
        {
            return PodcastDiscoveryErrors.Disabled;
        }

        if (!await _gate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            return PodcastDiscoveryErrors.RateLimited;
        }

        try
        {
            var key = (request.Query.Trim(), request.Limit);
            var now = time.GetUtcNow();
            if (_cache.TryGetValue(key, out var cached) && now - cached.At < TimeSpan.FromMinutes(10))
            {
                return cached.Response;
            }

            if (now < _nextRequest)
            {
                return PodcastDiscoveryErrors.RateLimited;
            }

            _nextRequest = now.AddSeconds(3);
            using var client = http.CreateClient(HttpClientName);
            using var message = new HttpRequestMessage(HttpMethod.Get,
                $"https://itunes.apple.com/search?media=podcast&entity=podcast&version=2&limit={request.Limit}&term={Uri.EscapeDataString(key.Item1)}");
            var sent = await GuardedHttp.SendAsync(client, message, cancellationToken).ConfigureAwait(false);
            if (sent.IsFailure)
            {
                return PodcastDiscoveryErrors.Unavailable;
            }

            using var response = sent.Value;
            if (!response.IsSuccessStatusCode)
            {
                if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
                {
                    var retry = response.Headers.RetryAfter;
                    var retryAt = retry?.Date ?? now.Add(retry?.Delta ?? TimeSpan.FromMinutes(1));
                    if (retryAt > _nextRequest) _nextRequest = retryAt;
                    return PodcastDiscoveryErrors.RateLimited;
                }

                return PodcastDiscoveryErrors.Unavailable;
            }

            using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
            {
                return PodcastDiscoveryErrors.Unavailable;
            }

            var items = new List<PodcastDiscoveryEntry>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var result in results.EnumerateArray())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var feed = WebUrl(Text(result, "feedUrl"));
                var title = Text(result, "collectionName");
                if (feed is not null && !string.IsNullOrWhiteSpace(title) && title.Length <= 500 && seen.Add(feed))
                {
                    items.Add(new PodcastDiscoveryEntry(title, feed, Text(result, "artistName"), WebUrl(Text(result, "collectionViewUrl"))));
                    if (items.Count == request.Limit)
                    {
                        break;
                    }
                }
            }

            var answer = new PodcastDiscoveryResponse("apple-podcasts", items);
            if (_cache.Count >= 100)
            {
                _cache.Clear();
            }

            _cache[key] = (now, answer);
            return answer;
        }
        catch (JsonException)
        {
            return PodcastDiscoveryErrors.Unavailable;
        }
        catch (HttpRequestException)
        {
            return PodcastDiscoveryErrors.Unavailable;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return PodcastDiscoveryErrors.Unavailable;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc/>
    public void Dispose() => _gate.Dispose();

    private static string? Text(JsonElement item, string name) => item.ValueKind == JsonValueKind.Object
        && item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string? WebUrl(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var url)
        && url.Scheme is "https" or "http" && string.IsNullOrEmpty(url.UserInfo) && url.AbsoluteUri.Length <= 2048
        ? url.AbsoluteUri : null;
}
