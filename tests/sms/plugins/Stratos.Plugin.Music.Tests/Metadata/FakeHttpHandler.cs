// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Text;

namespace Stratos.Plugin.Music.Tests.Metadata;

/// <summary>One request a fake service received.</summary>
/// <param name="Uri">The full address.</param>
/// <param name="UserAgent">The User-Agent header as sent.</param>
/// <param name="At">When it arrived (the machine's clock).</param>
internal sealed record RecordedRequest(Uri Uri, string UserAgent, DateTimeOffset At);

/// <summary>
/// Plays an outside service from recorded answers: routes by a part of the address, each with a queue of answers (the
/// last one repeats). An address no route knows is a 404. No test reaches the internet.
/// </summary>
internal sealed class FakeHttpHandler : HttpMessageHandler
{
    private readonly Lock _gate = new();
    private readonly List<(string Contains, Queue<Func<HttpResponseMessage>> Answers)> _routes = [];
    private readonly List<RecordedRequest> _requests = [];

    /// <summary>Gets the requests received so far.</summary>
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

    /// <summary>Reads a fixture.</summary>
    /// <param name="name">Its file name.</param>
    /// <returns>Its text.</returns>
    public static string Fixture(string name)
    {
        using var stream = typeof(FakeHttpHandler).Assembly.GetManifestResourceStream($"Fixtures/{name}")
            ?? throw new InvalidOperationException($"No fixture named {name}.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>An answer of a JSON fixture.</summary>
    /// <param name="fixture">The fixture's name.</param>
    /// <returns>The answer.</returns>
    public static Func<HttpResponseMessage> Json(string fixture) => () => JsonText(Fixture(fixture));

    /// <summary>An answer of JSON text.</summary>
    /// <param name="json">The text.</param>
    /// <returns>The answer.</returns>
    public static HttpResponseMessage JsonText(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>An answer of a bare status.</summary>
    /// <param name="status">The status.</param>
    /// <returns>The answer.</returns>
    public static Func<HttpResponseMessage> Status(HttpStatusCode status) => () => new HttpResponseMessage(status) { Content = new StringContent("{}") };

    /// <summary>Answers requests whose address contains a text.</summary>
    /// <param name="contains">The text.</param>
    /// <param name="answers">The answers in order; the last repeats.</param>
    public void On(string contains, params Func<HttpResponseMessage>[] answers)
    {
        lock (_gate)
        {
            _routes.Add((contains, new Queue<Func<HttpResponseMessage>>(answers)));
        }
    }

    /// <inheritdoc/>
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        lock (_gate)
        {
            _requests.Add(new RecordedRequest(uri, request.Headers.UserAgent.ToString(), TimeProvider.System.GetUtcNow()));
            foreach (var (contains, answers) in _routes)
            {
                if (Uri.UnescapeDataString(uri.AbsoluteUri).Contains(contains, StringComparison.Ordinal))
                {
                    var answer = answers.Count > 1 ? answers.Dequeue() : answers.Peek();
                    return Task.FromResult(answer());
                }
            }
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
