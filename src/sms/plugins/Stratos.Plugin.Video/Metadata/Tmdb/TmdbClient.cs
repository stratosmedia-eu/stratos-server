// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Stratos.Core.Metadata;
using Stratos.Core.Net;
using Stratos.Core.Results;

namespace Stratos.Plugin.Video.Metadata.Tmdb;

/// <summary>
/// Sends GET requests to TMDb with the user's key and keeps the answers in memory.
/// </summary>
/// <remarks>
/// <para>
/// <b>The key</b> travels only in the <c>Authorization: Bearer</c> header, never in a URL, and is never
/// logged. Without a key (or with a <c>BaseUrl</c> that is not https) no request is made.
/// </para>
/// <para>
/// <b>Retries, backoff, <c>Retry-After</c>, and the rate limit</b> live in the resilience handler of the
/// named <see cref="HttpClientName"/> client (see <see cref="TmdbServiceCollectionExtensions"/>), so a
/// call here either gets a final answer or an <see cref="TmdbOutcome.Unavailable"/>. Redirects are followed by
/// <see cref="GuardedHttp.SendAsync"/>, every hop through the address guard (SEC-03.2). After a 401 the
/// client holds all requests back for <see cref="TmdbOptions.KeyRejectedPause"/>, so a wrong key does not
/// turn a library scan into thousands of rejected calls.
/// </para>
/// <para>Thread-safe. Register one instance for the whole server.</para>
/// </remarks>
internal sealed partial class TmdbClient
{
    /// <summary>The name of the <see cref="HttpClient"/> that carries the resilience handler.</summary>
    public const string HttpClientName = "stratos-tmdb";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly TmdbOptions _options;
    private readonly IProviderKeyStore? _keys;
    private readonly TimeProvider _clock;
    private readonly ILogger<TmdbClient> _logger;
    private readonly TmdbResponseCache _cache;
    private readonly IProviderResponseStore? _store;
    private int _purged;
    private long _pausedUntilTicks;

    /// <summary>Creates the client.</summary>
    /// <param name="httpClientFactory">Makes the HTTP client of <see cref="HttpClientName"/>.</param>
    /// <param name="options">The settings, including the key.</param>
    /// <param name="clock">The clock for cache expiry and the pause after a rejected key.</param>
    /// <param name="logger">Where problems are recorded (never the key).</param>
    /// <param name="keys">The keys the admin entered in the settings; a stored key wins over the configured one. Without it only the configuration counts.</param>
    /// <param name="store">Keeps the answers across restarts, each with its staggered refresh date (GAPS #10). Without it the answers live in memory only.</param>
    public TmdbClient(
        IHttpClientFactory httpClientFactory,
        IOptions<TmdbOptions> options,
        TimeProvider clock,
        ILogger<TmdbClient> logger,
        IProviderKeyStore? keys = null,
        IProviderResponseStore? store = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _keys = keys;
        _store = store;
        _clock = clock;
        _logger = logger;
        _cache = new TmdbResponseCache(clock, _options.CacheMaxEntries);
    }

    /// <summary>The identifier of TMDb in <see cref="IProviderKeyStore"/> and in the settings route.</summary>
    public const string ProviderId = "tmdb";

    /// <summary>Gets a value that tells whether a key is set, in the settings or in the configuration.</summary>
    public bool HasKey => (_keys?.Contains(ProviderId) ?? false) || !string.IsNullOrWhiteSpace(_options.ApiKey);

    /// <summary>Checks a key with one call to TMDb's configuration route; a key TMDb accepts also lifts the pause after a rejected one.</summary>
    /// <param name="apiKey">The candidate key (the API Read Access Token).</param>
    /// <param name="cancellationToken">Token to cancel the request.</param>
    /// <returns>Success, a validation error when TMDb answers 401, or an unprocessable error when TMDb cannot be reached.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> CheckKeyAsync(string apiKey, CancellationToken cancellationToken)
    {
        if (!TryGetHttpsUri(_options.BaseUrl, out _))
        {
            return Error.Unprocessable("tmdb.addressInvalid", "The TMDb BaseUrl in the configuration is not an absolute https address.");
        }

        try
        {
            using var http = _httpClientFactory.CreateClient(HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("configuration", UriKind.Relative));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            var sent = await GuardedHttp.SendAsync(http, request, cancellationToken).ConfigureAwait(false);
            if (sent.IsFailure)
            {
                LogRefused(sent.Error.Code);
                return Error.Unprocessable("tmdb.unreachable", "The address guard refused the TMDb address.");
            }

            using var response = sent.Value;
            if (response.StatusCode == HttpStatusCode.OK)
            {
                Volatile.Write(ref _pausedUntilTicks, 0);
                return Result.Success();
            }

            return response.StatusCode == HttpStatusCode.Unauthorized
                ? Error.Validation("tmdb.keyRejected", "TMDb rejected the key. Use the API Read Access Token, not the v3 API key.")
                : Error.Unprocessable("tmdb.unreachable", $"TMDb answered with status {(int)response.StatusCode}; the key could not be checked.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutException or ExecutionRejectedException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogRequestFailed(ex);
            return Error.Unprocessable("tmdb.unreachable", "TMDb did not answer in time or could not be reached; the key could not be checked.");
        }
    }

    /// <summary>Gets the base address of TMDb's image server, with a trailing slash.</summary>
    public string ImageBaseUrl => TryGetHttpsUri(_options.ImageBaseUrl, out var uri) ? uri.AbsoluteUri : string.Empty;

    /// <summary>Reads an address and checks it is an absolute https URL.</summary>
    /// <param name="value">The configured address.</param>
    /// <param name="uri">The address with a trailing slash, so that relative paths append to it.</param>
    /// <returns><c>true</c> when <paramref name="value"/> is usable.</returns>
    public static bool TryGetHttpsUri(string? value, out Uri uri)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var parsed) && parsed.Scheme == Uri.UriSchemeHttps)
        {
            uri = value!.EndsWith('/') ? parsed : new Uri(value + "/");
            return true;
        }

        uri = null!;
        return false;
    }

    /// <summary>Tells why TMDb cannot be asked right now.</summary>
    /// <returns>A short reason without secrets, or <c>null</c> when requests may be sent.</returns>
    public string? GetUnavailableReason()
    {
        if (!HasKey)
        {
            return "no TMDb API key configured";
        }

        if (!TryGetHttpsUri(_options.BaseUrl, out _))
        {
            return "the TMDb BaseUrl is not an absolute https address";
        }

        if (!TryGetHttpsUri(_options.ImageBaseUrl, out _))
        {
            return "the TMDb ImageBaseUrl is not an absolute https address";
        }

        if (Volatile.Read(ref _pausedUntilTicks) > _clock.GetUtcNow().UtcTicks)
        {
            return "TMDb rejected the API key (401); requests are paused (use the API Read Access Token, not the v3 API key)";
        }

        return null;
    }

    /// <summary>Gets one document from TMDb, from the cache when it is fresh.</summary>
    /// <typeparam name="T">The type the JSON is read as.</typeparam>
    /// <param name="pathAndQuery">The path below the base address, without a leading slash, with the query string.</param>
    /// <param name="cancellationToken">Token to cancel the request.</param>
    /// <returns>The document, <see cref="TmdbOutcome.NotFound"/>, or <see cref="TmdbOutcome.Unavailable"/>.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<TmdbResponse<T>> GetAsync<T>(string pathAndQuery, CancellationToken cancellationToken)
        where T : class
    {
        if (GetUnavailableReason() is { } reason)
        {
            return TmdbResponse<T>.Unavailable(reason);
        }

        if (_cache.TryGet(pathAndQuery, out var cached))
        {
            return cached is T hit ? TmdbResponse<T>.Ok(hit) : TmdbResponse<T>.NotFound();
        }

        var stored = await ReadStoredAsync<T>(pathAndQuery, cancellationToken).ConfigureAwait(false);
        if (stored is { } fromStore)
        {
            return fromStore;
        }

        try
        {
            using var http = _httpClientFactory.CreateClient(HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(pathAndQuery, UriKind.Relative));
            var apiKey = _keys is null ? null : await _keys.FindAsync(ProviderId, cancellationToken).ConfigureAwait(false);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey ?? _options.ApiKey);
            // The body is buffered, so the client's size limit (8 MB) applies; TMDb answers are small.
            var sent = await GuardedHttp.SendAsync(http, request, cancellationToken).ConfigureAwait(false);
            if (sent.IsFailure)
            {
                LogRefused(sent.Error.Code);
                return TmdbResponse<T>.Unavailable("the SSRF guard refused the TMDb address (" + sent.Error.Code + ")");
            }

            using var response = sent.Value;
            return await ReadAsync<T>(pathAndQuery, response, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutException or ExecutionRejectedException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // The resilience handler has retried already; what reaches here is final.
            LogRequestFailed(ex);
            return TmdbResponse<T>.Unavailable("TMDb did not answer in time or could not be reached");
        }
    }

    private async Task<TmdbResponse<T>> ReadAsync<T>(string key, HttpResponseMessage response, CancellationToken cancellationToken)
        where T : class
    {
        switch (response.StatusCode)
        {
            case HttpStatusCode.OK:
                return await ReadBodyAsync<T>(key, response, cancellationToken).ConfigureAwait(false);

            case HttpStatusCode.NotFound:
                _cache.Set(key, null, _options.NotFoundCacheLifetime);
                await StoreAsync(key, null, cancellationToken).ConfigureAwait(false);
                return TmdbResponse<T>.NotFound();

            case HttpStatusCode.Unauthorized:
                Volatile.Write(ref _pausedUntilTicks, (_clock.GetUtcNow() + _options.KeyRejectedPause).UtcTicks);
                LogKeyRejected(_options.KeyRejectedPause);
                return TmdbResponse<T>.Unavailable("TMDb rejected the API key (401); use the API Read Access Token, not the v3 API key");

            case HttpStatusCode.TooManyRequests:
                return TmdbResponse<T>.Unavailable("TMDb is rate limiting this server (429)");

            default:
                return TmdbResponse<T>.Unavailable($"TMDb answered with status {(int)response.StatusCode}");
        }
    }

    private async Task<TmdbResponse<T>> ReadBodyAsync<T>(string key, HttpResponseMessage response, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var value = JsonSerializer.Deserialize<T>(body, TmdbJson.Options);
            if (value is null)
            {
                return TmdbResponse<T>.Unavailable("TMDb sent an empty answer");
            }

            _cache.Set(key, value, EffectiveCacheLifetime());
            await StoreAsync(key, body, cancellationToken).ConfigureAwait(false);
            return TmdbResponse<T>.Ok(value);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            LogUnreadable(ex);
            return TmdbResponse<T>.Unavailable("TMDb sent an answer that could not be read");
        }
    }

    // Looks the request up in the stored answers (GAPS #10). A row that is due is ignored, so TMDb is asked again; a row
    // that cannot be read as T (the model changed) is ignored too. Any store failure only costs a request to TMDb.
    private async Task<TmdbResponse<T>?> ReadStoredAsync<T>(string key, CancellationToken cancellationToken)
        where T : class
    {
        if (_store is null)
        {
            return null;
        }

        try
        {
            await PurgeOnceAsync(cancellationToken).ConfigureAwait(false);
            var row = await _store.GetAsync(ProviderId, key, cancellationToken).ConfigureAwait(false);
            var now = _clock.GetUtcNow();
            if (row is null || row.NextRefreshAt <= now || now - row.FetchedAt >= TmdbRefreshSchedule.Limit)
            {
                return null;
            }

            var remaining = row.NextRefreshAt - now;
            if (row.Body is null)
            {
                _cache.Set(key, null, Min(remaining, _options.NotFoundCacheLifetime));
                return TmdbResponse<T>.NotFound();
            }

            var value = JsonSerializer.Deserialize<T>(row.Body, TmdbJson.Options);
            if (value is null)
            {
                return null;
            }

            _cache.Set(key, value, Min(remaining, EffectiveCacheLifetime()));
            return TmdbResponse<T>.Ok(value);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or DbException)
        {
            LogStoreFailed(ex);
            return null;
        }
    }

    private async Task StoreAsync(string key, string? body, CancellationToken cancellationToken)
    {
        if (_store is null)
        {
            return;
        }

        try
        {
            var now = _clock.GetUtcNow();
            var previous = await _store.GetAsync(ProviderId, key, cancellationToken).ConfigureAwait(false);
            await _store.SetAsync(
                new StoredProviderResponse(ProviderId, key, body, now, TmdbRefreshSchedule.Next(key, now, previous is null)),
                cancellationToken).ConfigureAwait(false);
        }
        catch (DbException ex)
        {
            LogStoreFailed(ex);
        }
    }

    // Once per process: answers older than TMDb's limit that nothing asked for since go away.
    private async Task PurgeOnceAsync(CancellationToken cancellationToken)
    {
        if (_store is not null && Interlocked.Exchange(ref _purged, 1) == 0)
        {
            await _store.DeleteFetchedBeforeAsync(ProviderId, _clock.GetUtcNow() - TmdbRefreshSchedule.Limit, cancellationToken).ConfigureAwait(false);
        }
    }

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    private TimeSpan EffectiveCacheLifetime() => _options.CacheLifetime < TmdbOptions.MaxCacheLifetime
        ? _options.CacheLifetime
        : TmdbOptions.MaxCacheLifetime;

    [LoggerMessage(Level = LogLevel.Warning, Message = "A request to TMDb failed after its retries.")]
    private partial void LogRequestFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The address guard refused the request to TMDb ({Code}). Check the TMDb BaseUrl.")]
    private partial void LogRefused(string code);

    [LoggerMessage(Level = LogLevel.Error, Message = "TMDb rejected the API key (401). Requests to TMDb are paused for {Pause}.")]
    private partial void LogKeyRejected(TimeSpan pause);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The stored TMDb answers could not be used; TMDb is asked instead.")]
    private partial void LogStoreFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "TMDb sent an answer that could not be read.")]
    private partial void LogUnreadable(Exception exception);
}
