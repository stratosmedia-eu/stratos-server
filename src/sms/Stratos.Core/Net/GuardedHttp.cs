// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Stratos.Core.Results;

namespace Stratos.Core.Net;

/// <summary>
/// The guarded way to fetch something from an address the server did not choose: a handler whose
/// connections are checked by <see cref="GuardedConnect"/>, and a send method that follows redirects
/// through the same check.
/// </summary>
public static class GuardedHttp
{
    /// <summary>The most redirects <see cref="SendAsync"/> follows.</summary>
    public const int MaxRedirects = 5;

    // The request headers that carry no credential and may follow a redirect to another origin. Everything
    // else (Authorization, Cookie, Proxy-Authorization, API-key headers of any name) stays with the origin it was meant for.
    private static readonly HashSet<string> _crossOriginHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Accept", "Accept-Charset", "Accept-Language", "User-Agent", "Cache-Control", "Pragma",
    };

    /// <summary>Creates the handler for an <see cref="HttpClient"/> that fetches from untrusted addresses.</summary>
    /// <param name="policy">Which addresses may be connected to.</param>
    /// <param name="resolver">Looks up a host name. <c>null</c> uses DNS.</param>
    /// <returns>A handler that does not follow redirects and does not use a proxy.</returns>
    /// <remarks>
    /// <para>
    /// <see cref="SocketsHttpHandler.AllowAutoRedirect"/> is off: a redirect may point anywhere, so
    /// <see cref="SendAsync"/> follows it and checks every hop.
    /// </para>
    /// <para>
    /// <see cref="SocketsHttpHandler.UseProxy"/> is off. With a proxy the handler connects to the proxy and
    /// the proxy resolves the target, which the guard could not check.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="policy"/> is <c>null</c>.</exception>
    public static SocketsHttpHandler CreateHandler(
        OutboundAddressPolicy policy,
        Func<string, CancellationToken, Task<IPAddress[]>>? resolver = null) =>
        CreateHandler(new GuardedConnect(policy, resolver));

    /// <summary>Creates the handler around a ready <see cref="GuardedConnect"/>.</summary>
    /// <param name="guard">The connect callback.</param>
    /// <returns>A handler that does not follow redirects and does not use a proxy.</returns>
    internal static SocketsHttpHandler CreateHandler(GuardedConnect guard) => new()
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        ConnectCallback = guard.ConnectAsync,
    };

    /// <summary>Sends a request and follows its redirects, each through the same address check.</summary>
    /// <param name="client">
    /// A client built on <see cref="CreateHandler(OutboundAddressPolicy, Func{string, CancellationToken, Task{IPAddress[]}}?)"/>.
    /// Its handler must not follow redirects itself.
    /// </param>
    /// <param name="request">The request. A relative address is resolved against <see cref="HttpClient.BaseAddress"/>.</param>
    /// <param name="cancellationToken">Token to cancel the request.</param>
    /// <returns>
    /// The final response, which the caller disposes; <see cref="NetErrors.AddressBlocked"/> when a hop
    /// reaches a refused address; <see cref="NetErrors.RedirectRefused"/> for a redirect to another
    /// scheme than http or https or from https to http; or <see cref="NetErrors.TooManyRedirects"/>.
    /// </returns>
    /// <remarks>
    /// A redirect to another origin (scheme, host, or port) keeps only the request headers that carry no credential
    /// (<c>Accept</c>, <c>Accept-Charset</c>, <c>Accept-Language</c>, <c>User-Agent</c>, <c>Cache-Control</c>,
    /// <c>Pragma</c>); <c>Authorization</c>, cookies, and API-key headers of any name stay behind. Because
    /// <see cref="HttpClient"/> adds its <see cref="HttpClient.DefaultRequestHeaders"/> to every hop, a client may
    /// only have those harmless headers there: credentials belong on the request. 301, 302, and 303 turn
    /// a request that has a body into a GET without one; 307 and 308 keep the method and the body.
    /// A 3xx answer without a <c>Location</c> header is returned as it is.
    /// </remarks>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">
    /// Thrown when the client has a default request header other than the harmless ones above, such as
    /// <c>Authorization</c> or an API key, which would follow every redirect.
    /// </exception>
    /// <exception cref="HttpRequestException">Thrown when the request fails for a reason other than a refused address.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public static async Task<Result<HttpResponseMessage>> SendAsync(
        HttpClient client,
        HttpRequestMessage request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(request);
        foreach (var header in client.DefaultRequestHeaders)
        {
            if (!_crossOriginHeaders.Contains(header.Key))
            {
                throw new ArgumentException(
                    $"The client's default header '{header.Key}' would be sent on every redirect, also to another host. Set it on the request instead.",
                    nameof(client));
            }
        }

        var current = request;
        var currentUri = Absolute(client, request);
        for (var followed = 0; ; followed++)
        {
            HttpResponseMessage response;
            try
            {
                response = await client.SendAsync(current, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException ex) when (IsBlocked(ex))
            {
                return NetErrors.AddressBlocked;
            }

            if (!IsRedirect(response.StatusCode) || response.Headers.Location is not { } location)
            {
                return response;
            }

            var next = new Uri(currentUri, location);
            if (!IsHttp(next) || (currentUri.Scheme == Uri.UriSchemeHttps && next.Scheme != Uri.UriSchemeHttps))
            {
                response.Dispose();
                return NetErrors.RedirectRefused;
            }

            if (followed == MaxRedirects)
            {
                response.Dispose();
                return NetErrors.TooManyRedirects;
            }

            var statusCode = response.StatusCode;
            response.Dispose();
            current = CreateRedirected(current, statusCode, currentUri, next);
            currentUri = next;
        }
    }

    private static Uri Absolute(HttpClient client, HttpRequestMessage request) => request.RequestUri switch
    {
        { IsAbsoluteUri: true } uri => uri,
        { } relative when client.BaseAddress is { } baseAddress => new Uri(baseAddress, relative),
        _ => throw new InvalidOperationException("The request has no absolute address and the client has no base address."),
    };

    private static bool IsBlocked(Exception exception)
    {
        for (var inner = exception; inner is not null; inner = inner.InnerException)
        {
            if (inner is OutboundAddressBlockedException)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsRedirect(HttpStatusCode status) =>
        status is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
            or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;

    private static bool IsHttp(Uri uri) => uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;

    private static HttpRequestMessage CreateRedirected(HttpRequestMessage previous, HttpStatusCode status, Uri from, Uri to)
    {
        var keepMethod = status is HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect
            || previous.Method == HttpMethod.Get
            || previous.Method == HttpMethod.Head;
        var next = new HttpRequestMessage(keepMethod ? previous.Method : HttpMethod.Get, to)
        {
            Version = previous.Version,
            VersionPolicy = previous.VersionPolicy,
        };

        var sameOrigin = from.Scheme == to.Scheme
            && string.Equals(from.IdnHost, to.IdnHost, StringComparison.OrdinalIgnoreCase)
            && from.Port == to.Port;
        foreach (var header in previous.Headers)
        {
            if (sameOrigin || _crossOriginHeaders.Contains(header.Key))
            {
                next.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        foreach (var option in previous.Options)
        {
            next.Options.Set(new HttpRequestOptionsKey<object?>(option.Key), option.Value);
        }

        if (status is HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect && previous.Content is { } content)
        {
            next.Content = content;
        }

        return next;
    }
}
