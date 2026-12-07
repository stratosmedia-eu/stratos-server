// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Stratos.Core.Storage;
using Stratos.MediaServer.MediaInputs;
using Stratos.MediaServer.Tests.Identity;
using Stratos.Sdk.Libraries;

namespace Stratos.MediaServer.Tests.MediaInputs;

/// <summary>
/// Tests for <see cref="LoopbackMediaEndpoint"/> on single requests: who may ask, which paths exist, and how ranges are
/// answered.
/// </summary>
public sealed class LoopbackMediaEndpointTests
{
    private const string FilePath = "Movies/Alpha (2001)/Alpha 1080p.mkv";

    private static readonly byte[] Content = Enumerable.Range(0, 10_000).Select(index => (byte)(index * 7)).ToArray();

    private readonly RemoteStorageProvider _provider = new();
    private readonly LoopbackMediaLeases _leases = new(new ManualTimeProvider(DateTimeOffset.UnixEpoch));
    private readonly LoopbackMediaLeases.Lease _lease;
    private readonly Uri _url;

    /// <summary>Initializes a new instance of the <see cref="LoopbackMediaEndpointTests"/> class.</summary>
    public LoopbackMediaEndpointTests()
    {
        _provider.Add(FilePath, Content);
        _provider.Add("Movies/Other.mkv", [1, 2, 3]);
        _lease = _leases.Issue(RemoteStorageProvider.Root, FilePath, TimeSpan.FromMinutes(5));
        _url = LoopbackMediaEndpoint.UrlFor(new Uri("http://127.0.0.1:41000/"), _lease);
    }

    /// <summary>Verifies that the URL names the file's escaped name after the lease ID and carries the token in the query.</summary>
    [Fact]
    public void UrlFor_Lease_HasIdNameAndToken()
    {
        // Assert
        _url.AbsolutePath.Should().Be($"/media/{_lease.Id}/Alpha%201080p.mkv");
        _url.Query.Should().Be($"?token={_lease.Token}");
    }

    /// <summary>Verifies that a request without a range gets the whole file and learns that ranges are accepted.</summary>
    [Fact]
    public async Task HandleAsync_NoRange_ReturnsWholeFile()
    {
        // Act
        var context = await SendAsync(_url);

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        context.Response.Headers.AcceptRanges.ToString().Should().Be("bytes");
        context.Response.ContentLength.Should().Be(Content.Length);
        Body(context).Should().Equal(Content);
    }

    /// <summary>Verifies that a range in the middle of the file returns exactly those bytes as a 206 with the right Content-Range.</summary>
    [Fact]
    public async Task HandleAsync_RangeInTheMiddle_ReturnsThoseBytes()
    {
        // Act
        var context = await SendAsync(_url, request => request.Headers.Range = "bytes=4000-4999");

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status206PartialContent);
        context.Response.Headers.ContentRange.ToString().Should().Be($"bytes 4000-4999/{Content.Length}");
        context.Response.Headers.AcceptRanges.ToString().Should().Be("bytes");
        Body(context).Should().Equal(Content[4000..5000]);
        _provider.ReadPositions.Should().Contain(4000, "the provider's stream was sought, not read from the start");
        _provider.ReadPositions.Should().NotContain(0);
    }

    /// <summary>Verifies the open-ended and suffix forms of a range, which FFmpeg uses.</summary>
    /// <param name="range">The Range header.</param>
    /// <param name="first">The first byte expected.</param>
    [Theory]
    [InlineData("bytes=9000-", 9000)]
    [InlineData("bytes=-250", 9750)]
    [InlineData("bytes=0-", 0)]
    public async Task HandleAsync_OpenRange_ReturnsToTheEnd(string range, int first)
    {
        // Act
        var context = await SendAsync(_url, request => request.Headers.Range = range);

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status206PartialContent);
        context.Response.Headers.ContentRange.ToString().Should().Be($"bytes {first}-{Content.Length - 1}/{Content.Length}");
        Body(context).Should().Equal(Content[first..]);
    }

    /// <summary>Verifies that a range past the end of the file is answered with 416.</summary>
    [Fact]
    public async Task HandleAsync_RangePastEnd_Returns416()
    {
        // Act
        var context = await SendAsync(_url, request => request.Headers.Range = "bytes=20000-");

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status416RangeNotSatisfiable);
        context.Response.Headers.ContentRange.ToString().Should().Be($"bytes */{Content.Length}");
    }

    /// <summary>
    /// Verifies that a request that arrives from or on a non-loopback address is refused, although the path and the token
    /// are right: another host never gets the file, even if the listener were reachable.
    /// </summary>
    /// <param name="remote">The address of the caller.</param>
    /// <param name="local">The address the request arrived on.</param>
    [Theory]
    [InlineData("192.168.1.20", "127.0.0.1")]
    [InlineData("127.0.0.1", "192.168.1.5")]
    [InlineData("10.0.0.7", "10.0.0.5")]
    [InlineData("fe80::1", "::1")]
    [InlineData("::ffff:192.168.1.20", "::ffff:127.0.0.1")]
    public async Task HandleAsync_NonLoopbackAddress_Returns403(string remote, string local)
    {
        // Act
        var context = await SendAsync(_url, configureConnection: connection =>
        {
            connection.RemoteIpAddress = IPAddress.Parse(remote);
            connection.LocalIpAddress = IPAddress.Parse(local);
        });

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        Body(context).Should().BeEmpty();
        _provider.Opened.Should().Be(0);
    }

    /// <summary>Verifies that an IPv4 loopback address mapped into IPv6 counts as loopback.</summary>
    [Fact]
    public async Task HandleAsync_MappedLoopbackAddress_IsServed()
    {
        // Act
        var context = await SendAsync(_url, configureConnection: connection =>
        {
            connection.RemoteIpAddress = IPAddress.Parse("::ffff:127.0.0.1");
            connection.LocalIpAddress = IPAddress.Parse("::ffff:127.0.0.1");
        });

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    /// <summary>Verifies that a Host header that names anything but a loopback IP address is refused (DNS rebinding).</summary>
    /// <param name="host">The Host header.</param>
    [Theory]
    [InlineData("evil.example:41000")]
    [InlineData("localhost:41000")]
    [InlineData("192.168.1.5:41000")]
    public async Task HandleAsync_NonLoopbackHost_Returns403(string host)
    {
        // Act
        var context = await SendAsync(_url, request => request.Host = new HostString(host));

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
    }

    /// <summary>Verifies that only GET is answered.</summary>
    /// <param name="method">The method.</param>
    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    [InlineData("HEAD")]
    public async Task HandleAsync_OtherMethod_Returns405(string method)
    {
        // Act
        var context = await SendAsync(_url, request => request.Method = method);

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status405MethodNotAllowed);
        _provider.Opened.Should().Be(0);
    }

    /// <summary>Verifies that every path but the leased one is a 404, also with the right token: no listing, no other file.</summary>
    /// <param name="pathAfterId">What follows <c>/media/{id}</c>.</param>
    [Theory]
    [InlineData("")]
    [InlineData("/")]
    [InlineData("/Other.mkv")]
    [InlineData("/Alpha%201080p.mkv/")]
    [InlineData("/Alpha%201080p.mkv/x")]
    [InlineData("/..%2FOther.mkv")]
    [InlineData("/alpha%201080p.mkv")]
    public async Task HandleAsync_OtherPath_Returns404(string pathAfterId)
    {
        // Act
        var context = await SendAsync(new Uri($"http://127.0.0.1:41000/media/{_lease.Id}{pathAfterId}?token={_lease.Token}"));

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status404NotFound);
        _provider.Opened.Should().Be(0);
    }

    /// <summary>Verifies that paths outside <c>/media/</c> are a 404.</summary>
    /// <param name="path">The path.</param>
    [Theory]
    [InlineData("/")]
    [InlineData("/media")]
    [InlineData("/media/")]
    [InlineData("/health")]
    public async Task HandleAsync_UnknownRoute_Returns404(string path)
    {
        // Act
        var context = await SendAsync(new Uri($"http://127.0.0.1:41000{path}?token={_lease.Token}"));

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status404NotFound);
    }

    /// <summary>Verifies that a wrong, missing, or repeated token is a 404, the same as an unknown lease.</summary>
    /// <param name="query">The query string.</param>
    [Theory]
    [InlineData("")]
    [InlineData("?token=")]
    [InlineData("?token=AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("?other=1")]
    public async Task HandleAsync_WrongToken_Returns404(string query)
    {
        // Act
        var context = await SendAsync(new Uri(_url.GetLeftPart(UriPartial.Path) + query));

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status404NotFound);
        _provider.Opened.Should().Be(0);
    }

    /// <summary>Verifies that the token given twice is not accepted.</summary>
    [Fact]
    public async Task HandleAsync_TokenTwice_Returns404()
    {
        // Act
        var context = await SendAsync(new Uri($"{_url}&token={_lease.Token}"));

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status404NotFound);
    }

    /// <summary>Verifies that a revoked lease's URL is a 404.</summary>
    [Fact]
    public async Task HandleAsync_RevokedLease_Returns404()
    {
        // Arrange
        _leases.Revoke(_lease);

        // Act
        var context = await SendAsync(_url);

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status404NotFound);
    }

    /// <summary>Verifies that an offline root is a 503, so FFmpeg fails and the caller sees an offline root, not a missing file.</summary>
    [Fact]
    public async Task HandleAsync_RootOffline_Returns503()
    {
        // Arrange
        _provider.Offline = true;

        // Act
        var context = await SendAsync(_url);

        // Assert
        context.Response.StatusCode.Should().Be(StatusCodes.Status503ServiceUnavailable);
    }

    private static byte[] Body(HttpContext context) => ((MemoryStream)context.Response.Body).ToArray();

    private async Task<HttpContext> SendAsync(Uri url, Action<HttpRequest>? configure = null, Action<ConnectionInfo>? configureConnection = null)
    {
        var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Connection.RemoteIpAddress = IPAddress.Loopback;
        context.Connection.LocalIpAddress = IPAddress.Loopback;
        context.Request.Method = HttpMethods.Get;
        context.Request.Scheme = "http";
        context.Request.Host = new HostString(url.Authority);
        context.Request.Path = PathString.FromUriComponent(url.AbsolutePath);
        context.Request.QueryString = new QueryString(url.Query);
        context.Response.Body = new MemoryStream();
        configure?.Invoke(context.Request);
        configureConnection?.Invoke(context.Connection);

        var providers = new Dictionary<StorageKind, IStorageProvider> { [StorageKind.Smb] = _provider };
        await LoopbackMediaEndpoint.HandleAsync(context, _leases, providers, NullLogger.Instance, TestContext.Current.CancellationToken);
        return context;
    }
}
