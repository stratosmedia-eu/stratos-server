// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace Stratos.Plugin.Video.Tests.Metadata.Tmdb;

/// <summary>What the fake TMDb received.</summary>
/// <param name="PathAndQuery">Path and query string of the request, e.g. <c>/3/movie/900001?language=en</c>.</param>
/// <param name="Authorization">The <c>Authorization</c> header, or <c>null</c>.</param>
internal sealed record RecordedRequest(string PathAndQuery, AuthenticationHeaderValue? Authorization);

/// <summary>
/// Stands in for api.themoviedb.org: answers from hand-written JSON fixtures and records every request.
/// No live call is ever made.
/// </summary>
internal sealed class FakeTmdbHandler : HttpMessageHandler
{
    private readonly Lock _gate = new();
    private readonly List<Route> _routes = [];
    private readonly List<RecordedRequest> _requests = [];

    /// <summary>Gets a copy of the requests received so far.</summary>
    public IReadOnlyList<RecordedRequest> Requests
    {
        get
        {
            lock (_gate)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>Loads a fixture file by name.</summary>
    /// <param name="name">The file name, e.g. <c>movie-900001.json</c>.</param>
    /// <returns>The JSON text.</returns>
    public static string Fixture(string name)
    {
        using var stream = typeof(FakeTmdbHandler).Assembly.GetManifestResourceStream($"Fixtures/{name}")
            ?? throw new InvalidOperationException($"No fixture named {name}.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>A 200 answer with the JSON of a fixture.</summary>
    /// <param name="fixture">The fixture file name.</param>
    /// <returns>A factory for the response.</returns>
    public static Func<HttpResponseMessage> Json(string fixture) => () => JsonText(Fixture(fixture));

    /// <summary>A 200 answer with the given JSON text.</summary>
    /// <param name="json">The body.</param>
    /// <returns>The response.</returns>
    public static HttpResponseMessage JsonText(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>An answer with only a status, optionally with <c>Retry-After</c> in seconds.</summary>
    /// <param name="status">The status code.</param>
    /// <param name="retryAfterSeconds">The delay TMDb asks for, or <c>null</c>.</param>
    /// <returns>A factory for the response.</returns>
    public static Func<HttpResponseMessage> Status(HttpStatusCode status, int? retryAfterSeconds = null) => () =>
    {
        var response = new HttpResponseMessage(status)
        {
            Content = new StringContent("{\"status_code\":0,\"status_message\":\"fixture\",\"success\":false}", Encoding.UTF8, "application/json"),
        };
        if (retryAfterSeconds is { } seconds)
        {
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds));
        }

        return response;
    };

    /// <summary>Answers requests whose path and query contain a text. Calls get the responses in turn; the last one repeats.</summary>
    /// <param name="contains">Text that the path and query contain (case-sensitive).</param>
    /// <param name="responses">The responses, in the order they are given.</param>
    public void On(string contains, params Func<HttpResponseMessage>[] responses)
    {
        lock (_gate)
        {
            _routes.Add(new Route(contains, [.. responses.Select(response => (Func<CancellationToken, Task<HttpResponseMessage>>)(_ => Task.FromResult(response())))]));
        }
    }

    /// <summary>Answers requests whose path and query contain a text with a response that takes its time (a hung server).</summary>
    /// <param name="contains">Text that the path and query contain (case-sensitive).</param>
    /// <param name="respond">Makes the response; it receives the token that the caller's timeout cancels.</param>
    public void OnAsync(string contains, Func<CancellationToken, Task<HttpResponseMessage>> respond)
    {
        lock (_gate)
        {
            _routes.Add(new Route(contains, [respond]));
        }
    }

    /// <summary>Counts the requests whose path and query contain a text.</summary>
    /// <param name="contains">The text.</param>
    /// <returns>The number of requests.</returns>
    public int Count(string contains) => Requests.Count(request => request.PathAndQuery.Contains(contains, StringComparison.Ordinal));

    /// <inheritdoc/>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var pathAndQuery = request.RequestUri!.PathAndQuery;
        Func<CancellationToken, Task<HttpResponseMessage>> respond;
        lock (_gate)
        {
            _requests.Add(new RecordedRequest(pathAndQuery, request.Headers.Authorization));
            var route = _routes.Find(candidate => pathAndQuery.Contains(candidate.Contains, StringComparison.Ordinal))
                ?? throw new InvalidOperationException($"The fake TMDb has no route for {pathAndQuery}.");
            respond = route.Responses[Math.Min(route.Calls++, route.Responses.Length - 1)];
        }

        // Yield so that callers never depend on a synchronous answer.
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        return await respond(cancellationToken);
    }

    private sealed class Route(string contains, Func<CancellationToken, Task<HttpResponseMessage>>[] responses)
    {
        public string Contains { get; } = contains;

        public Func<CancellationToken, Task<HttpResponseMessage>>[] Responses { get; } = responses;

        public int Calls { get; set; }
    }
}
