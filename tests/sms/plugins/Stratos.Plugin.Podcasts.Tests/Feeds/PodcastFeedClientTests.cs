// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Stratos.Core.Net;
using Stratos.Plugin.Podcasts.Feeds;

namespace Stratos.Plugin.Podcasts.Tests.Feeds;

/// <summary>Tests for <see cref="PodcastFeedClient"/>: the address guard, conditional requests, and limits.</summary>
public sealed class PodcastFeedClientTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies that feed addresses on private, local, and link-local networks are refused by the address guard, whether
    /// written as an IP address or as a name that resolves to one, and no connection is made.
    /// </summary>
    /// <param name="url">The feed address.</param>
    /// <param name="resolvesTo">The address the name resolves to.</param>
    [Theory]
    [InlineData("http://127.0.0.1/feed.xml", "127.0.0.1")]
    [InlineData("http://192.168.1.10:8080/feed", "192.168.1.10")]
    [InlineData("http://[::1]/feed", "::1")]
    [InlineData("http://nas.example.com/feed", "10.0.0.5")]
    [InlineData("http://metadata.example.com/latest", "169.254.169.254")]
    [InlineData("http://cgnat.example.com/feed", "100.64.0.1")]
    public async Task FetchAsync_PrivateAddress_IsBlocked(string url, string resolvesTo)
    {
        // Arrange
        var factory = new GuardedFactory(_ => Task.FromResult(new[] { IPAddress.Parse(resolvesTo) }));
        var client = new PodcastFeedClient(factory, Options.Create(new PodcastOptions()), NullLogger<PodcastFeedClient>.Instance);

        // Act
        var fetched = await client.FetchAsync(new Uri(url), null, null, Cancel);

        // Assert
        fetched.IsFailure.Should().BeTrue();
        fetched.Error.Code.Should().Be("podcasts.feedAddressBlocked");
    }

    /// <summary>Verifies that the stored validators are sent and a 304 keeps them, with no document.</summary>
    [Fact]
    public async Task FetchAsync_Validators_AreSentAndNotModifiedIsAnswered()
    {
        // Arrange
        var server = new FakeFeedServer().ThenStatus(HttpStatusCode.NotModified);
        var client = new PodcastFeedClient(server, Options.Create(new PodcastOptions()), NullLogger<PodcastFeedClient>.Instance);

        // Act
        var fetched = await client.FetchAsync(new Uri("https://podcast.example.com/feed"), "\"v1\"", "Tue, 13 Oct 2026 06:00:00 GMT", Cancel);

        // Assert
        fetched.Value.NotModified.Should().BeTrue();
        fetched.Value.ETag.Should().Be("\"v1\"");
        fetched.Value.LastModified.Should().Be("Tue, 13 Oct 2026 06:00:00 GMT");
        var request = server.Requests.Should().ContainSingle().Subject;
        request.Headers.GetValues("If-None-Match").Should().Equal("\"v1\"");
        request.Headers.GetValues("If-Modified-Since").Should().Equal("Tue, 13 Oct 2026 06:00:00 GMT");
    }

    /// <summary>Verifies that a 200 brings the document and the new validators.</summary>
    [Fact]
    public async Task FetchAsync_Ok_ReturnsDocumentAndValidators()
    {
        // Arrange
        var server = new FakeFeedServer().ThenFeed(FeedDocuments.Atom, "\"v2\"");
        var client = new PodcastFeedClient(server, Options.Create(new PodcastOptions()), NullLogger<PodcastFeedClient>.Instance);

        // Act
        var fetched = await client.FetchAsync(new Uri("https://atom.example.com/feed"), null, null, Cancel);

        // Assert
        fetched.Value.NotModified.Should().BeFalse();
        fetched.Value.Document.Length.Should().Be(FeedDocuments.Bytes(FeedDocuments.Atom).Length);
        fetched.Value.ETag.Should().Be("\"v2\"");
        fetched.Value.LastModified.Should().Be("Tue, 13 Oct 2026 06:00:00 GMT");
        server.Requests.Single().Headers.Contains("If-None-Match").Should().BeFalse();
    }

    /// <summary>Verifies the answers that are not a feed: errors, a feed over the limit, an address the client refuses.</summary>
    /// <param name="scenario">What happens.</param>
    /// <param name="code">The expected error code.</param>
    [Theory]
    [InlineData("serverError", "podcasts.feedUnavailable")]
    [InlineData("notFound", "podcasts.feedUnavailable")]
    [InlineData("tooLarge", "podcasts.feedTooLarge")]
    [InlineData("ftp", "podcasts.feedUrlInvalid")]
    public async Task FetchAsync_NotAFeed_ReturnsError(string scenario, string code)
    {
        // Arrange
        var server = scenario switch
        {
            "serverError" => new FakeFeedServer().ThenStatus(HttpStatusCode.InternalServerError),
            "notFound" => new FakeFeedServer().ThenStatus(HttpStatusCode.NotFound),
            _ => new FakeFeedServer().ThenFeed(FeedDocuments.Rss),
        };
        var client = new PodcastFeedClient(server, Options.Create(new PodcastOptions { MaxFeedBytes = 200 }), NullLogger<PodcastFeedClient>.Instance);
        var url = scenario == "ftp" ? new Uri("ftp://podcast.example.com/feed") : new Uri("https://podcast.example.com/feed");

        // Act
        var fetched = await client.FetchAsync(url, null, null, Cancel);

        // Assert
        fetched.Error.Code.Should().Be(code);
    }

    // The real guarded handler, with a resolver that answers what the test says instead of DNS.
    private sealed class GuardedFactory(Func<string, Task<IPAddress[]>> resolve) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(GuardedHttp.CreateHandler(OutboundAddressPolicy.Public, (host, _) => resolve(host)));
    }
}
