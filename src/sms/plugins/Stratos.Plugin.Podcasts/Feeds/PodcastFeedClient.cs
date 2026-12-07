// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Stratos.Core.Net;
using Stratos.Core.Results;

namespace Stratos.Plugin.Podcasts.Feeds;

/// <summary>
/// Fetches feeds: only through the address guard (<see cref="GuardedHttp"/>, public addresses only, every redirect
/// checked), with a conditional request (<c>If-None-Match</c>, <c>If-Modified-Since</c>), and with a size limit.
/// </summary>
/// <param name="http">Creates the guarded client (<see cref="HttpClientName"/>).</param>
/// <param name="options">The plugin's settings.</param>
/// <param name="logger">Logs failed requests, never the address's query (it may carry a private token of the listener).</param>
internal sealed partial class PodcastFeedClient(IHttpClientFactory http, IOptions<PodcastOptions> options, ILogger<PodcastFeedClient> logger)
{
    /// <summary>The name of the guarded HTTP client.</summary>
    public const string HttpClientName = "Stratos.Plugin.Podcasts.Feeds";

    /// <summary>Fetches a feed unless it is unchanged since the validators were given.</summary>
    /// <param name="feedUrl">The feed's address.</param>
    /// <param name="etag">The validator of the stored copy, or <c>null</c>.</param>
    /// <param name="lastModified">The date of the stored copy as the server gave it, or <c>null</c>.</param>
    /// <param name="cancellationToken">Token to cancel the request.</param>
    /// <returns>
    /// The feed or "not modified"; <see cref="PodcastErrors.FeedUrlInvalid"/>; <see cref="PodcastErrors.FeedAddressBlocked"/>
    /// when the guard refused an address; <see cref="PodcastErrors.FeedTooLarge"/>; or <see cref="PodcastErrors.FeedUnavailable"/>.
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<FeedFetch>> FetchAsync(Uri feedUrl, string? etag, string? lastModified, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(feedUrl);
        if (PodcastText.Url(feedUrl.OriginalString) is null)
        {
            return PodcastErrors.FeedUrlInvalid;
        }

        try
        {
            using var client = http.CreateClient(HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, feedUrl);
            if (!string.IsNullOrEmpty(etag))
            {
                request.Headers.TryAddWithoutValidation("If-None-Match", etag);
            }

            if (!string.IsNullOrEmpty(lastModified))
            {
                request.Headers.TryAddWithoutValidation("If-Modified-Since", lastModified);
            }

            var sent = await GuardedHttp.SendAsync(client, request, cancellationToken).ConfigureAwait(false);
            if (sent.IsFailure)
            {
                return sent.Error.Code == NetErrors.AddressBlockedCode ? PodcastErrors.FeedAddressBlocked : PodcastErrors.FeedUnavailable;
            }

            using var response = sent.Value;
            var newTag = response.Headers.ETag?.ToString();
            var newDate = response.Content.Headers.LastModified?.ToString("R", CultureInfo.InvariantCulture);
            if (response.StatusCode == HttpStatusCode.NotModified)
            {
                return FeedFetch.Unchanged(newTag ?? etag, newDate ?? lastModified);
            }

            if (response.StatusCode != HttpStatusCode.OK)
            {
                LogStatus(feedUrl.Host, (int)response.StatusCode);
                return PodcastErrors.FeedUnavailable;
            }

            if (response.Content.Headers.ContentLength > options.Value.MaxFeedBytes)
            {
                return PodcastErrors.FeedTooLarge;
            }

            var document = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            return document.LongLength > options.Value.MaxFeedBytes
                ? PodcastErrors.FeedTooLarge
                : new FeedFetch(false, document, newTag, newDate);
        }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // Over the buffer limit of the client is an HttpRequestException as well: the feed is then refused like any
            // other that cannot be fetched, and tried again later.
            LogFailed(feedUrl.Host, ex);
            return PodcastErrors.FeedUnavailable;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The feed at {Host} answered with status {Status}.")]
    private partial void LogStatus(string host, int status);

    [LoggerMessage(Level = LogLevel.Information, Message = "The feed at {Host} could not be fetched.")]
    private partial void LogFailed(string host, Exception exception);
}
