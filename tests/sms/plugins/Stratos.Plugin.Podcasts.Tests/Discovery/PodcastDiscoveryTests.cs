// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Stratos.Core.Net;
using Stratos.Plugin.Podcasts.Discovery;
using Stratos.Plugin.Podcasts.Tests.Feeds;
using Stratos.Sdk.Podcasts;

namespace Stratos.Plugin.Podcasts.Tests.Discovery;

/// <summary>Directory consent, bounded searches, mapped data, and redirect origin restrictions.</summary>
public sealed class PodcastDiscoveryTests
{
    private const string Answer = """{"results":[{"collectionName":"A show","artistName":"A publisher","feedUrl":"https://podcast.example.org/rss","collectionViewUrl":"https://podcasts.apple.com/podcast/id123"},{"collectionName":"duplicate","feedUrl":"https://podcast.example.org/rss"},{"collectionName":"bad","feedUrl":"file:///etc/passwd"}]}""";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Default settings cause zero requests, even for a valid search.</summary>
    [Fact]
    public async Task SearchAsync_Disabled_DoesNotCreateRequest()
    {
        using var server = new FakeFeedServer();
        using var service = new PodcastDiscoveryService(server, Options.Create(new PodcastDiscoveryOptions()), TimeProvider.System);

        (await service.SearchAsync(new("a show"), Ct)).Error.Should().Be(PodcastDiscoveryErrors.Disabled);

        server.Requests.Should().BeEmpty();
    }

    /// <summary>Invalid input is refused before any request leaves the server.</summary>
    /// <param name="query">The input text.</param>
    /// <param name="limit">The number requested.</param>
    [Theory]
    [InlineData("", 20)]
    [InlineData("test\nprivate", 20)]
    [InlineData("a", 101)]
    [InlineData("a", 0)]
    public async Task SearchAsync_InvalidInput_NoRequest(string query, int limit)
    {
        using var server = new FakeFeedServer();
        using var service = Enabled(server);

        (await service.SearchAsync(new(query, limit), Ct)).Error.Should().Be(PodcastDiscoveryErrors.Invalid);

        server.Requests.Should().BeEmpty();
    }

    /// <summary>Maps only safe feed addresses, deduplicates matches and caches without another outside call.</summary>
    [Fact]
    public async Task SearchAsync_ValidAnswer_MapsAndCaches()
    {
        using var server = new FakeFeedServer().Then(() => Json(Answer));
        using var service = Enabled(server);

        var result = await service.SearchAsync(new("show & friends", 5), Ct);
        var cached = await service.SearchAsync(new("show & friends", 5), Ct);

        result.IsSuccess.Should().BeTrue();
        result.Value.Provider.Should().Be("apple-podcasts");
        result.Value.Items.Should().ContainSingle().Which.Should().Be(new PodcastDiscoveryEntry("A show", "https://podcast.example.org/rss", "A publisher", "https://podcasts.apple.com/podcast/id123"));
        cached.Value.Should().BeSameAs(result.Value);
        server.Requests.Should().ContainSingle();
        var uri = server.Requests[0].RequestUri ?? throw new InvalidDataException();
        uri.Host.Should().Be("itunes.apple.com");
        uri.Query.Should().Contain("term=show%20%26%20friends").And.Contain("limit=5");
    }

    /// <summary>Concurrent or closely spaced uncached searches cannot flood the directory.</summary>
    [Fact]
    public async Task SearchAsync_SecondUncachedQuery_RateLimited()
    {
        using var server = new FakeFeedServer().Then(() => Json(Answer));
        using var service = Enabled(server);
        await service.SearchAsync(new("first"), Ct);

        (await service.SearchAsync(new("second"), Ct)).Error.Should().Be(PodcastDiscoveryErrors.RateLimited);
        server.Requests.Should().ContainSingle();
    }

    /// <summary>Malformed and unsuccessful responses become stable errors without returning provider bodies.</summary>
    /// <param name="body">The response body.</param>
    /// <param name="status">The provider's status code.</param>
    [Theory]
    [InlineData("not json", 200)]
    [InlineData("{}", 200)]
    [InlineData("[]", 200)]
    [InlineData("private provider details", 500)]
    public async Task SearchAsync_InvalidResponse_ReturnsStableError(string body, int status)
    {
        using var server = new FakeFeedServer().Then(() => new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body) });
        using var service = Enabled(server);

        (await service.SearchAsync(new("test"), Ct)).Error.Should().Be(PodcastDiscoveryErrors.Unavailable);
    }

    /// <summary>A redirect to a different public or private origin is rejected before its HTTP handler is called.</summary>
    [Fact]
    public async Task SearchAsync_RedirectOutsideDirectory_DoesNotSendSecondRequest()
    {
        using var server = new FakeFeedServer().Then(() =>
        {
            var answer = new HttpResponseMessage(HttpStatusCode.Redirect);
            answer.Headers.Location = new Uri("https://another.example.org/search");
            return answer;
        });
        using var handler = new PodcastDirectoryOriginHandler(server);
        using var client = new HttpClient(handler, disposeHandler: false);
        using var message = new HttpRequestMessage(HttpMethod.Get, "https://itunes.apple.com/search?term=test");

        var sent = await GuardedHttp.SendAsync(client, message, Ct);

        sent.Value.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        sent.Value.Dispose();
        server.Requests.Should().ContainSingle();
    }

    /// <summary>A provider cannot remove the server-wide minimum interval with Retry-After zero.</summary>
    [Fact]
    public async Task SearchAsync_ZeroRetryAfter_PreservesMinimumInterval()
    {
        using var server = new FakeFeedServer().Then(() =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.Zero);
            return response;
        });
        using var service = new PodcastDiscoveryService(server, Options.Create(new PodcastDiscoveryOptions { Enabled = true }), new FixedClock());

        (await service.SearchAsync(new("first"), Ct)).Error.Should().Be(PodcastDiscoveryErrors.RateLimited);
        (await service.SearchAsync(new("second"), Ct)).Error.Should().Be(PodcastDiscoveryErrors.RateLimited);
        server.Requests.Should().ContainSingle();
    }

    private sealed class FixedClock : TimeProvider
    {
        /// <inheritdoc/>
        public override DateTimeOffset GetUtcNow() => new(2026, 10, 24, 7, 0, 0, TimeSpan.Zero);
    }

    /// <summary>Production registration binds consent and disables named-client request logging.</summary>
    [Fact]
    public async Task Registration_Enabled_DoesNotLogDirectoryRequests()
    {
        using var server = new FakeFeedServer().Then(() => Json(Answer));
        using var logs = new CapturedLogs();
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.AddProvider(logs));
        services.AddSingleton(TimeProvider.System);
        using var configuration = new ConfigurationManager { ["Discovery:Enabled"] = "true" };
        services.AddPodcastDiscovery(configuration);
        services.AddHttpClient(PodcastDiscoveryService.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => server);
        await using var provider = services.BuildServiceProvider();

        var result = await provider.GetRequiredService<PodcastDiscoveryService>().SearchAsync(new("private directory text"), Ct);

        result.IsSuccess.Should().BeTrue();
        server.Requests.Should().ContainSingle();
        logs.Categories.Should().NotContain(category => category.StartsWith("System.Net.Http.HttpClient.stratos-podcast-discovery", StringComparison.Ordinal));
    }

    private sealed class CapturedLogs : ILoggerProvider
    {
        internal System.Collections.Concurrent.ConcurrentQueue<string> Categories { get; } = new();
        /// <inheritdoc/>
        public ILogger CreateLogger(string categoryName) => new CapturedLogger(categoryName, Categories);
        /// <inheritdoc/>
        public void Dispose() { }
        private sealed class CapturedLogger(string category, System.Collections.Concurrent.ConcurrentQueue<string> categories) : ILogger
        {
            /// <inheritdoc/>
            public bool IsEnabled(LogLevel logLevel) => true;
            /// <inheritdoc/>
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            /// <inheritdoc/>
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => categories.Enqueue(category);
        }
    }

    private static PodcastDiscoveryService Enabled(IHttpClientFactory factory) =>
        new(factory, Options.Create(new PodcastDiscoveryOptions { Enabled = true }), TimeProvider.System);

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };
}
