// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Stratos.Core.Net;
using Stratos.Core.Results;

namespace Stratos.Plugin.Video.Metadata.Omdb;

/// <summary>
/// Looks titles up in OMDb with the admin's key (VID-08.3b). The key comes from <see cref="IProviderKeyStore"/> only; with no
/// key nothing is called. OMDb takes the key only as a query parameter, so the request address carries it: the address is
/// never logged, and no error or exception of this client includes it (the transport failure is replaced by a fixed error).
/// </summary>
/// <param name="httpClientFactory">Makes the HTTP client of <see cref="HttpClientName"/>.</param>
/// <param name="options">The OMDb settings.</param>
/// <param name="keys">The protected store of the admin's keys; <c>null</c> when there is none, which means no key.</param>
internal sealed class OmdbClient(IHttpClientFactory httpClientFactory, IOptions<OmdbOptions> options, IProviderKeyStore? keys = null)
{
    /// <summary>The name of the HTTP client that reaches OMDb through the address guard.</summary>
    public const string HttpClientName = "stratos-omdb";

    /// <summary>The identifier of OMDb in <see cref="IProviderKeyStore"/> and in the settings route.</summary>
    public const string ProviderId = "omdb";

    /// <summary>A title OMDb knows, used to check a key without looking up anything the admin asked for.</summary>
    private const string CheckTitle = "tt0111161";

    /// <summary>Gets whether a key is stored.</summary>
    public bool HasKey => keys?.Contains(ProviderId) ?? false;

    /// <summary>Looks one title up by its IMDb id.</summary>
    /// <param name="imdbId">The IMDb id, for example <c>tt0111161</c>.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The ratings; <see cref="OmdbTitle.None"/> when OMDb does not know the title, or when no key is stored (nothing was called).</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<OmdbTitle>> LookupAsync(string imdbId, CancellationToken cancellationToken = default)
    {
        if (!IsImdbId(imdbId))
        {
            return Result.Success(OmdbTitle.None);
        }

        var key = keys is null ? null : await keys.FindAsync(ProviderId, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(key))
        {
            return Result.Success(OmdbTitle.None);
        }

        return await CallAsync(imdbId, key, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Checks a candidate key with one call; the key is not stored here.</summary>
    /// <param name="apiKey">The key to check.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success when OMDb accepts the key; <see cref="OmdbErrors.KeyRejected"/> or <see cref="OmdbErrors.Unavailable"/> otherwise.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> CheckKeyAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        var answer = await CallAsync(CheckTitle, apiKey, cancellationToken).ConfigureAwait(false);
        return answer.IsSuccess ? Result.Success() : Result.Failure(answer.Error);
    }

    /// <summary>Gets the address of the OMDb API, or <c>null</c> when the configured one is not an absolute HTTPS address.</summary>
    /// <returns>The address, or <c>null</c>.</returns>
    public Uri? BaseAddressOrNull() =>
        Uri.TryCreate(options.Value.BaseUrl, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null;

    private async Task<Result<OmdbTitle>> CallAsync(string imdbId, string key, CancellationToken cancellationToken)
    {
        var baseAddress = BaseAddressOrNull();
        if (baseAddress is null)
        {
            return OmdbErrors.Unavailable;
        }

        // The key is in this address only; it never reaches a log line, an exception message or a cache key.
        var address = new Uri(baseAddress, "?i=" + Uri.EscapeDataString(imdbId) + "&apikey=" + Uri.EscapeDataString(key));
        try
        {
            using var http = httpClientFactory.CreateClient(HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, address);
            var sent = await GuardedHttp.SendAsync(http, request, cancellationToken).ConfigureAwait(false);
            if (!sent.IsSuccess)
            {
                return OmdbErrors.Unavailable;
            }

            using var response = sent.Value;
            if (!response.IsSuccessStatusCode)
            {
                return OmdbErrors.Unavailable;
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return Parse(body);
        }
        catch (HttpRequestException)
        {
            return OmdbErrors.Unavailable;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return OmdbErrors.Unavailable;
        }
    }

    /// <summary>Reads OMDb's JSON answer. Reads by name, with no reflection.</summary>
    /// <param name="json">The body of the answer.</param>
    /// <returns>The ratings, <see cref="OmdbTitle.None"/> for an unknown title, or an error.</returns>
    internal static Result<OmdbTitle> Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (Text(root, "Response") == "False")
            {
                return (Text(root, "Error") ?? string.Empty).Contains("Invalid API key", StringComparison.OrdinalIgnoreCase)
                    ? OmdbErrors.KeyRejected
                    : Result.Success(OmdbTitle.None);
            }

            double? rottenTomatoes = null;
            if (root.TryGetProperty("Ratings", out var ratings) && ratings.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in ratings.EnumerateArray())
                {
                    if (Text(entry, "Source") == "Rotten Tomatoes")
                    {
                        rottenTomatoes = Number(Text(entry, "Value")?.TrimEnd('%'));
                    }
                }
            }

            return Result.Success(new OmdbTitle(
                Number(Text(root, "imdbRating")),
                Whole(Text(root, "imdbVotes")),
                rottenTomatoes,
                Number(Text(root, "Metascore"))));
        }
        catch (JsonException)
        {
            return OmdbErrors.Unavailable;
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static double? Number(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static int? Whole(string? text) =>
        int.TryParse(text?.Replace(",", string.Empty, StringComparison.Ordinal), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static bool IsImdbId(string? value) =>
        value is { Length: >= 3 and <= 20 } && value.StartsWith("tt", StringComparison.Ordinal) && value[2..].All(char.IsAsciiDigit);
}
