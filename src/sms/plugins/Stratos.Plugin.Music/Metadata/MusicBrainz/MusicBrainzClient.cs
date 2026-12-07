// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Stratos.Core.Net;

namespace Stratos.Plugin.Music.Metadata.MusicBrainz;

/// <summary>
/// Asks the MusicBrainz web service for releases (MUS-03). Every request goes through the SSRF-guarded client
/// (SEC-03.2), one per <see cref="MusicBrainzOptions.MinRequestInterval"/> (the resilience pipeline's rate limiter),
/// and answers are cached in memory.
/// </summary>
internal sealed partial class MusicBrainzClient
{
    /// <summary>The name of the HTTP client.</summary>
    public const string HttpClientName = "stratos-musicbrainz";

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);
    private readonly IHttpClientFactory _http;
    private readonly MusicBrainzOptions _options;
    private readonly ILogger<MusicBrainzClient> _logger;
    private readonly ResponseCache _cache;

    /// <summary>Initializes the client.</summary>
    /// <param name="http">Makes the guarded HTTP client.</param>
    /// <param name="options">The settings.</param>
    /// <param name="clock">The clock (for the cache).</param>
    /// <param name="logger">The log.</param>
    public MusicBrainzClient(IHttpClientFactory http, IOptions<MusicBrainzOptions> options, TimeProvider clock, ILogger<MusicBrainzClient> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _http = http;
        _options = options.Value;
        _logger = logger;
        _cache = new ResponseCache(clock, _options.CacheMaxEntries);
    }

    /// <summary>Gets a value indicating whether lookups are switched on and the address is usable.</summary>
    public bool IsEnabled => _options.Enabled && TryGetHttpsUri(_options.BaseUrl, out _);

    /// <summary>Gets the settings.</summary>
    public MusicBrainzOptions Options => _options;

    /// <summary>Reads an absolute https address, with a trailing slash so relative paths append.</summary>
    /// <param name="value">The configured address.</param>
    /// <param name="uri">The address.</param>
    /// <returns><c>true</c> when it is an absolute https address.</returns>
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

    /// <summary>Looks up a release with its release group and artists.</summary>
    /// <param name="releaseId">The release ID.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The release, nothing, or no answer.</returns>
    public Task<LookupResult<MbRelease>> GetReleaseAsync(Guid releaseId, CancellationToken cancellationToken = default) =>
        GetAsync<MbRelease>($"release/{releaseId:D}?inc=release-groups+artist-credits+media&fmt=json", cancellationToken);

    /// <summary>Searches releases by title and artist.</summary>
    /// <param name="title">The album title.</param>
    /// <param name="artist">The album artist credit; <c>null</c> for a compilation (searched by title alone).</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The releases, best first; nothing, or no answer.</returns>
    public Task<LookupResult<MbReleaseSearch>> SearchReleasesAsync(string title, string? artist, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(title);
        var query = new StringBuilder("release:").Append(Quote(title));
        if (artist is not null)
        {
            query.Append(" AND artist:").Append(Quote(artist));
        }

        return GetAsync<MbReleaseSearch>($"release/?query={Uri.EscapeDataString(query.ToString())}&limit=5&fmt=json", cancellationToken);
    }

    /// <summary>Quotes a value for MusicBrainz' Lucene query syntax: a phrase, with quotes and backslashes escaped.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The quoted phrase.</returns>
    internal static string Quote(string value) =>
        "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    private async Task<LookupResult<T>> GetAsync<T>(string pathAndQuery, CancellationToken cancellationToken)
        where T : class
    {
        if (!IsEnabled)
        {
            return LookupResult<T>.Unavailable("MusicBrainz lookups are switched off or the BaseUrl is not an https address");
        }

        if (_cache.TryGet(pathAndQuery, out var cached))
        {
            return cached is T hit ? LookupResult<T>.Found(hit) : LookupResult<T>.NotFound();
        }

        try
        {
            using var client = _http.CreateClient(HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(pathAndQuery, UriKind.Relative));
            var sent = await GuardedHttp.SendAsync(client, request, cancellationToken).ConfigureAwait(false);
            if (sent.IsFailure)
            {
                return LookupResult<T>.Unavailable("the SSRF guard refused the MusicBrainz address (" + sent.Error.Code + ")");
            }

            using var response = sent.Value;
            switch (response.StatusCode)
            {
                case HttpStatusCode.OK:
                    var value = await response.Content.ReadFromJsonAsync<T>(_json, cancellationToken).ConfigureAwait(false);
                    if (value is null)
                    {
                        return LookupResult<T>.Unavailable("MusicBrainz sent an empty answer");
                    }

                    _cache.Set(pathAndQuery, value, _options.CacheLifetime);
                    return LookupResult<T>.Found(value);
                case HttpStatusCode.NotFound:
                case HttpStatusCode.BadRequest:
                    _cache.Set(pathAndQuery, null, _options.NotFoundCacheLifetime);
                    return LookupResult<T>.NotFound();
                default:
                    return LookupResult<T>.Unavailable(string.Create(CultureInfo.InvariantCulture, $"MusicBrainz answered with status {(int)response.StatusCode}"));
            }
        }
        catch (JsonException)
        {
            return LookupResult<T>.Unavailable("MusicBrainz sent an answer that is not the expected JSON");
        }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutException or ExecutionRejectedException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // The resilience handler has retried already; what reaches here is final for now.
            LogRequestFailed(ex);
            return LookupResult<T>.Unavailable("MusicBrainz did not answer in time or could not be reached");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A MusicBrainz request failed after its retries.")]
    private partial void LogRequestFailed(Exception exception);
}
