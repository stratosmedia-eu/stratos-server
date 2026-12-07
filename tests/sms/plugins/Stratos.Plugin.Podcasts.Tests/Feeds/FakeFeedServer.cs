// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;

namespace Stratos.Plugin.Podcasts.Tests.Feeds;

/// <summary>Answers feed requests from a queue of answers and records each request's headers.</summary>
internal sealed class FakeFeedServer : HttpMessageHandler, IHttpClientFactory
{
    private readonly Queue<Func<HttpResponseMessage>> _answers = new();
    private readonly List<HttpRequestMessage> _requests = [];

    /// <summary>Gets the requests received, in order.</summary>
    public IReadOnlyList<HttpRequestMessage> Requests => _requests;

    /// <summary>Queues the next answer.</summary>
    /// <param name="answer">Makes the answer.</param>
    /// <returns>This server.</returns>
    public FakeFeedServer Then(Func<HttpResponseMessage> answer)
    {
        _answers.Enqueue(answer);
        return this;
    }

    /// <summary>Queues a 200 with a feed and validators.</summary>
    /// <param name="document">The feed.</param>
    /// <param name="etag">The ETag to send, or <c>null</c>.</param>
    /// <returns>This server.</returns>
    public FakeFeedServer ThenFeed(string document, string? etag = null) => Then(() =>
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(FeedDocuments.Bytes(document)) };
        if (etag is not null)
        {
            response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue(etag);
        }

        response.Content.Headers.LastModified = new DateTimeOffset(2026, 10, 13, 6, 0, 0, TimeSpan.Zero);
        return response;
    });

    /// <summary>Queues an answer with a status and no body.</summary>
    /// <param name="status">The status.</param>
    /// <returns>This server.</returns>
    public FakeFeedServer ThenStatus(HttpStatusCode status) => Then(() => new HttpResponseMessage(status));

    /// <inheritdoc/>
    public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

    /// <inheritdoc/>
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        _requests.Add(request);
        var answer = _answers.Count > 0 ? _answers.Dequeue()() : new HttpResponseMessage(HttpStatusCode.NotFound);
        answer.RequestMessage = request;
        return Task.FromResult(answer);
    }
}
