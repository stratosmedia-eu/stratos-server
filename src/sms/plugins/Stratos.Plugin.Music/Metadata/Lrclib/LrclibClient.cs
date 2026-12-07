// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Stratos.Core.Net;
using Stratos.Plugin.Music.Metadata.MusicBrainz;

namespace Stratos.Plugin.Music.Metadata.Lrclib;

/// <summary>
/// Asks LRCLIB for a track's lyrics by its signature (title, artist, album, duration), through the SSRF-guarded client
/// (SEC-03.2), at a fair pace. Nothing is sent while <see cref="LrclibOptions.Enabled"/> is off.
/// </summary>
internal sealed partial class LrclibClient
{
    /// <summary>The name of the HTTP client.</summary>
    public const string HttpClientName = "stratos-lrclib";

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);
    private readonly IHttpClientFactory _http;
    private readonly LrclibOptions _options;
    private readonly ILogger<LrclibClient> _logger;

    /// <summary>Initializes the client.</summary>
    /// <param name="http">Makes the guarded HTTP client.</param>
    /// <param name="options">The settings.</param>
    /// <param name="logger">The log.</param>
    public LrclibClient(IHttpClientFactory http, IOptions<LrclibOptions> options, ILogger<LrclibClient> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _http = http;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>Gets a value indicating whether LRCLIB is switched on and its address usable.</summary>
    public bool IsEnabled => _options.Enabled && MusicBrainzClient.TryGetHttpsUri(_options.BaseUrl, out _);

    /// <summary>Gets the settings.</summary>
    public LrclibOptions Options => _options;

    /// <summary>Gets the lyrics of a track.</summary>
    /// <param name="title">The track title.</param>
    /// <param name="artist">The track artist credit.</param>
    /// <param name="album">The album title, if known.</param>
    /// <param name="durationMs">The track's duration, if known (LRCLIB matches within two seconds).</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The lyrics record, nothing, or no answer.</returns>
    public async Task<LookupResult<LrclibLyrics>> GetAsync(string title, string artist, string? album, long? durationMs, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(artist);
        if (!IsEnabled)
        {
            return LookupResult<LrclibLyrics>.Unavailable("LRCLIB is switched off");
        }

        var query = $"api/get?track_name={Uri.EscapeDataString(title)}&artist_name={Uri.EscapeDataString(artist)}";
        if (album is not null)
        {
            query += $"&album_name={Uri.EscapeDataString(album)}";
        }

        if (durationMs is > 0)
        {
            query += string.Create(CultureInfo.InvariantCulture, $"&duration={Math.Round(durationMs.Value / 1000.0)}");
        }

        try
        {
            using var client = _http.CreateClient(HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(query, UriKind.Relative));
            var sent = await GuardedHttp.SendAsync(client, request, cancellationToken).ConfigureAwait(false);
            if (sent.IsFailure)
            {
                return LookupResult<LrclibLyrics>.Unavailable("the SSRF guard refused the LRCLIB address (" + sent.Error.Code + ")");
            }

            using var response = sent.Value;
            return response.StatusCode switch
            {
                HttpStatusCode.OK => await response.Content.ReadFromJsonAsync<LrclibLyrics>(_json, cancellationToken).ConfigureAwait(false) is { } found
                    ? LookupResult<LrclibLyrics>.Found(found)
                    : LookupResult<LrclibLyrics>.Unavailable("LRCLIB sent an empty answer"),
                HttpStatusCode.NotFound => LookupResult<LrclibLyrics>.NotFound(),
                _ => LookupResult<LrclibLyrics>.Unavailable(string.Create(CultureInfo.InvariantCulture, $"LRCLIB answered with status {(int)response.StatusCode}")),
            };
        }
        catch (JsonException)
        {
            return LookupResult<LrclibLyrics>.Unavailable("LRCLIB sent an answer that is not the expected JSON");
        }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutException or ExecutionRejectedException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogRequestFailed(ex);
            return LookupResult<LrclibLyrics>.Unavailable("LRCLIB did not answer in time or could not be reached");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "An LRCLIB request failed after its retries.")]
    private partial void LogRequestFailed(Exception exception);
}
