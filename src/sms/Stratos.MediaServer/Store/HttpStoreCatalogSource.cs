// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Stratos.Core.Net;
using Stratos.Core.Results;
using Stratos.Core.Store;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Store;

namespace Stratos.MediaServer.Store;

/// <summary>
/// Fetches catalogs through the SSRF guard (<see cref="GuardedHttp"/>, public addresses only, every redirect checked),
/// with a size cap, and reads them without trusting them: <see cref="CatalogVerifier"/> decides what counts.
/// </summary>
/// <param name="http">Makes the guarded client.</param>
/// <param name="logger">Logs why a store could not be read (never its content).</param>
internal sealed partial class HttpStoreCatalogSource(IHttpClientFactory http, ILogger<HttpStoreCatalogSource> logger) : IStoreCatalogSource
{
    /// <summary>The name of the guarded client.</summary>
    public const string HttpClientName = "orbit";

    /// <summary>The largest catalog file accepted, in bytes (the payload limit plus base64 and the signatures).</summary>
    public const int MaxCatalogBytes = 12 * 1024 * 1024;

    /// <inheritdoc/>
    public async Task<Result<SignedCatalogDto>> FetchAsync(Uri url, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        Result<HttpResponseMessage> sent;
        try
        {
            sent = await GuardedHttp.SendAsync(http.CreateClient(HttpClientName), request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException failure)
        {
            LogUnreachable(url.Host, failure.Message);
            return StoreErrors.StoreUnreachable;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogUnreachable(url.Host, "no answer in time");
            return StoreErrors.StoreUnreachable;
        }

        if (sent.IsFailure)
        {
            LogUnreachable(url.Host, sent.Error.Code);
            return StoreErrors.StoreUnreachable;
        }

        using var response = sent.Value;
        if (response.StatusCode != HttpStatusCode.OK)
        {
            LogStatus(url.Host, (int)response.StatusCode);
            return StoreErrors.StoreUnreachable;
        }

        try
        {
            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            return bytes.Length > MaxCatalogBytes
                ? StoreErrors.CatalogInvalid
                : JsonSerializer.Deserialize<SignedCatalogDto>(bytes, StratosJson.Options) is { } catalog ? catalog : StoreErrors.CatalogInvalid;
        }
        catch (JsonException)
        {
            return StoreErrors.CatalogInvalid;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The catalog of the store at {Host} could not be fetched: {Reason}")]
    private partial void LogUnreachable(string host, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "The catalog of the store at {Host} answered HTTP {Status}")]
    private partial void LogStatus(string host, int status);
}
