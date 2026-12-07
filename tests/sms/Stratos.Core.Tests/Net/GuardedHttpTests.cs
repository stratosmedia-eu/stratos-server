// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using Stratos.Core.Net;

namespace Stratos.Core.Tests.Net;

/// <summary>
/// Tests for <see cref="GuardedConnect"/> and <see cref="GuardedHttp"/> against a real HTTP server on the
/// loopback interface. The guard is the real one; only the last step, opening the socket, is pointed at the
/// loopback server so that "public" test addresses can be served without any network.
/// </summary>
public sealed class GuardedHttpTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static int Number(string path) => int.Parse(path.AsSpan(1), CultureInfo.InvariantCulture);

    /// <summary>Verifies that loopback addresses and names are refused before any connection is made, whatever the mode.</summary>
    /// <param name="host">The host part of the URL.</param>
    /// <param name="privateNetworks">Whether the policy that allows private networks is used.</param>
    [Theory]
    [InlineData("127.0.0.1", false)]
    [InlineData("localhost", false)]
    [InlineData("[::1]", false)]
    [InlineData("127.0.0.1", true)]
    [InlineData("localhost", true)]
    public async Task SendAsync_LoopbackServer_IsRefusedAndNeverContacted(string host, bool privateNetworks)
    {
        // Arrange
        using var server = new LoopbackServer(_ => LoopbackServer.Reply(200));
        var policy = privateNetworks ? OutboundAddressPolicy.PrivateNetworksAllowed : OutboundAddressPolicy.Public;
        using var client = new HttpClient(GuardedHttp.CreateHandler(policy));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://{host}:{server.Port}/");

        // Act
        var result = await GuardedHttp.SendAsync(client, request, Token);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(NetErrors.AddressBlockedCode);
        server.Connections.Should().Be(0);
    }

    /// <summary>Verifies that the handler does not follow redirects and does not go through a proxy.</summary>
    [Fact]
    public void CreateHandler_Always_TurnsOffRedirectsAndProxy()
    {
        // Act
        using var handler = GuardedHttp.CreateHandler(OutboundAddressPolicy.Public);

        // Assert
        handler.AllowAutoRedirect.Should().BeFalse();
        handler.UseProxy.Should().BeFalse();
        handler.ConnectCallback.Should().NotBeNull();
    }

    /// <summary>
    /// Verifies the DNS rebinding defence: the connection goes to the address that was checked, the name is not
    /// resolved a second time for it, and the next request is checked again and refused.
    /// </summary>
    [Fact]
    public async Task SendAsync_HostThatRebindsToLoopback_ConnectsToCheckedAddressThenRefuses()
    {
        // Arrange
        using var server = new LoopbackServer(_ => LoopbackServer.Reply(200));
        var answers = new Queue<IPAddress>([IPAddress.Parse("203.0.114.10"), IPAddress.Loopback]);
        using var rig = Rig.Create(server, host => answers.Count > 0 ? answers.Dequeue() : IPAddress.Loopback);
        var url = $"http://rebind.test:{server.Port}/";

        // Act
        using var first = new HttpRequestMessage(HttpMethod.Get, url);
        var firstResult = await GuardedHttp.SendAsync(rig.Client, first, Token);
        var resolvedAfterFirst = rig.Resolved.Count;
        using var second = new HttpRequestMessage(HttpMethod.Get, url);
        var secondResult = await GuardedHttp.SendAsync(rig.Client, second, Token);

        // Assert
        firstResult.IsSuccess.Should().BeTrue();
        using var response = firstResult.Value;
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        resolvedAfterFirst.Should().Be(1, "the name is resolved once, and the connection uses that answer");
        rig.Connected.Should().ContainSingle().Which.Address.Should().Be(IPAddress.Parse("203.0.114.10"));
        secondResult.IsFailure.Should().BeTrue();
        secondResult.Error.Code.Should().Be(NetErrors.AddressBlockedCode);
        rig.Resolved.Should().HaveCount(2, "the second request resolves again and is checked again");
        rig.Connected.Should().HaveCount(1, "nothing connected to 127.0.0.1");
        server.Requests.Should().HaveCount(1);
    }

    /// <summary>Verifies that a redirect to an address the policy refuses is not followed and nothing connects to it.</summary>
    /// <param name="target">The address in the <c>Location</c> header.</param>
    [Theory]
    [InlineData("http://10.0.0.5/secret")]
    [InlineData("http://192.168.1.1/")]
    [InlineData("http://127.0.0.1:1/")]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    [InlineData("http://100.64.0.1/")]
    [InlineData("http://[::1]/")]
    [InlineData("http://[::ffff:127.0.0.1]/")]
    [InlineData("http://internal.test/")]
    public async Task SendAsync_RedirectToRefusedAddress_ReturnsAddressBlocked(string target)
    {
        // Arrange
        using var server = new LoopbackServer(request => request.Path == "/start"
            ? LoopbackServer.Reply(302, target)
            : LoopbackServer.Reply(200));
        using var rig = Rig.Create(server, host => host == "internal.test" ? IPAddress.Parse("10.1.2.3") : IPAddress.Parse("203.0.114.10"));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://public.test:{server.Port}/start");

        // Act
        var result = await GuardedHttp.SendAsync(rig.Client, request, Token);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(NetErrors.AddressBlockedCode);
        rig.Connected.Should().ContainSingle("only the first hop connected");
        server.Requests.Should().ContainSingle();
    }

    /// <summary>Verifies that five redirects are followed and the sixth is refused.</summary>
    [Fact]
    public async Task SendAsync_SixRedirects_ReturnsTooManyRedirects()
    {
        // Arrange
        using var server = new LoopbackServer(request => LoopbackServer.Reply(302, $"/{Number(request.Path) + 1}"));
        using var rig = Rig.Create(server, _ => IPAddress.Parse("203.0.114.10"));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://public.test:{server.Port}/0");

        // Act
        var result = await GuardedHttp.SendAsync(rig.Client, request, Token);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(NetErrors.TooManyRedirects.Code);
        server.Requests.Should().HaveCount(GuardedHttp.MaxRedirects + 1);
    }

    /// <summary>Verifies that exactly five redirects are still followed to the final answer.</summary>
    [Fact]
    public async Task SendAsync_FiveRedirects_FollowsThemToTheEnd()
    {
        // Arrange
        using var server = new LoopbackServer(request => Number(request.Path) < GuardedHttp.MaxRedirects
            ? LoopbackServer.Reply(301, $"/{Number(request.Path) + 1}")
            : LoopbackServer.Reply(200));
        using var rig = Rig.Create(server, _ => IPAddress.Parse("203.0.114.10"));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://public.test:{server.Port}/0");

        // Act
        var result = await GuardedHttp.SendAsync(rig.Client, request, Token);

        // Assert
        result.IsSuccess.Should().BeTrue();
        using var response = result.Value;
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        server.Requests.Select(served => served.Path).Should().Equal("/0", "/1", "/2", "/3", "/4", "/5");
    }

    /// <summary>Verifies that a redirect from https to http is refused.</summary>
    [Fact]
    public async Task SendAsync_HttpsRedirectsToHttp_ReturnsRedirectRefused()
    {
        // Arrange
        using var server = new LoopbackServer(_ => LoopbackServer.Reply(302, "http://public.test/plain"), tls: true);
        using var rig = Rig.Create(server, _ => IPAddress.Parse("203.0.114.10"), trustServerCertificate: true);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://public.test:{server.Port}/start");

        // Act
        var result = await GuardedHttp.SendAsync(rig.Client, request, Token);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(NetErrors.RedirectRefused.Code);
        server.Requests.Should().ContainSingle();
        rig.Connected.Should().ContainSingle("the plain http address was never contacted");
    }

    /// <summary>Verifies that a redirect to a scheme other than http and https is refused.</summary>
    /// <param name="target">The address in the <c>Location</c> header.</param>
    [Theory]
    [InlineData("ftp://public.test/file")]
    [InlineData("file:///etc/passwd")]
    [InlineData("gopher://public.test/")]
    public async Task SendAsync_RedirectToOtherScheme_ReturnsRedirectRefused(string target)
    {
        // Arrange
        using var server = new LoopbackServer(_ => LoopbackServer.Reply(302, target));
        using var rig = Rig.Create(server, _ => IPAddress.Parse("203.0.114.10"));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://public.test:{server.Port}/start");

        // Act
        var result = await GuardedHttp.SendAsync(rig.Client, request, Token);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(NetErrors.RedirectRefused.Code);
    }

    /// <summary>
    /// Verifies the second read SEC-R3 (M1): on a redirect to another host only headers without credentials follow.
    /// Cookies, API-key headers of any name, and <c>Authorization</c> stay with the first host, which still got them.
    /// </summary>
    [Fact]
    public async Task SendAsync_RedirectToOtherHost_SendsNoCredentialHeaderOfAnyName()
    {
        // Arrange
        var port = 0;
        using var server = new LoopbackServer(request => request.Path == "/start"
            ? LoopbackServer.Reply(302, $"http://other.test:{port}/final")
            : LoopbackServer.Reply(200));
        port = server.Port;
        using var rig = Rig.Create(server, host => host == "other.test" ? IPAddress.Parse("203.0.114.20") : IPAddress.Parse("203.0.114.10"));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://public.test:{server.Port}/start");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "SECRET-BEARER");
        request.Headers.TryAddWithoutValidation("Cookie", "session=SECRET-COOKIE");
        request.Headers.TryAddWithoutValidation("X-Api-Key", "SECRET-KEY");
        request.Headers.TryAddWithoutValidation("Proxy-Authorization", "Basic SECRET-PROXY");
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("StratosTest", "1.0"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        // Act
        (await GuardedHttp.SendAsync(rig.Client, request, Token)).Value.Dispose();

        // Assert
        var byPath = server.Requests.ToDictionary(served => served.Path);
        string.Join('\n', byPath["/start"].HeaderLines).Should().Contain("SECRET-BEARER").And.Contain("SECRET-COOKIE").And.Contain("SECRET-KEY");
        var final = byPath["/final"];
        final.Host.Should().StartWith("other.test");
        final.HeaderLines.Should().NotContain(line => line.Contains("SECRET", StringComparison.Ordinal));
        final.HeaderLines.Should().Contain(line => line.StartsWith("User-Agent: StratosTest/1.0", StringComparison.Ordinal));
        final.HeaderLines.Should().Contain(line => line.StartsWith("Accept: application/json", StringComparison.Ordinal));
    }

    /// <summary>
    /// Verifies the second read SEC-R3 (L1): another port of the same host is another origin, so the credentials
    /// stay behind there too; the same host and port keeps them.
    /// </summary>
    [Fact]
    public async Task SendAsync_RedirectToOtherPortOfSameHost_DropsTheCredentials()
    {
        // Arrange: the rig routes every connection to this one server, so the other port shows only in the Host header.
        var otherPort = 0;
        using var server = new LoopbackServer(request => request.Path switch
        {
            "/other-port" => LoopbackServer.Reply(307, $"http://public.test:{otherPort}/other-final"),
            "/same-port" => LoopbackServer.Reply(307, "/same-final"),
            _ => LoopbackServer.Reply(200),
        });
        otherPort = server.Port + 1;
        using var rig = Rig.Create(server, _ => IPAddress.Parse("203.0.114.10"));

        // Act
        using var otherPortRequest = Get($"http://public.test:{server.Port}/other-port");
        using var samePortRequest = Get($"http://public.test:{server.Port}/same-port");
        (await GuardedHttp.SendAsync(rig.Client, otherPortRequest, Token)).Value.Dispose();
        (await GuardedHttp.SendAsync(rig.Client, samePortRequest, Token)).Value.Dispose();

        // Assert
        var byPath = server.Requests.ToDictionary(served => served.Path);
        byPath["/other-final"].Host.Should().Be($"public.test:{otherPort}");
        byPath["/other-final"].Authorization.Should().BeNull();
        byPath["/same-final"].Authorization.Should().Be("Bearer secret");

        static HttpRequestMessage Get(string url)
        {
            var message = new HttpRequestMessage(HttpMethod.Get, url);
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "secret");
            return message;
        }
    }

    /// <summary>
    /// Verifies the second read SEC-R3 (M1): a client whose default headers hold a credential is refused before
    /// anything is sent, because <see cref="HttpClient"/> would add it to every hop; harmless defaults are fine.
    /// </summary>
    /// <param name="header">A default header that carries a credential.</param>
    [Theory]
    [InlineData("Authorization")]
    [InlineData("Cookie")]
    [InlineData("X-Api-Key")]
    public async Task SendAsync_ClientWithCredentialInDefaultHeaders_ThrowsBeforeSending(string header)
    {
        // Arrange
        using var server = new LoopbackServer(_ => LoopbackServer.Reply(200));
        using var rig = Rig.Create(server, _ => IPAddress.Parse("203.0.114.10"));
        rig.Client.DefaultRequestHeaders.TryAddWithoutValidation(header, "SECRET");
        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://public.test:{server.Port}/");

        // Act
        var act = () => GuardedHttp.SendAsync(rig.Client, request, Token);

        // Assert
        (await act.Should().ThrowAsync<ArgumentException>()).Which.Message.Should().Contain(header);
        server.Connections.Should().Be(0);
    }

    /// <summary>Verifies that a client with only harmless default headers, as the TMDb client has, works.</summary>
    [Fact]
    public async Task SendAsync_ClientWithAcceptAndUserAgentDefaults_Sends()
    {
        // Arrange
        using var server = new LoopbackServer(_ => LoopbackServer.Reply(200));
        using var rig = Rig.Create(server, _ => IPAddress.Parse("203.0.114.10"));
        rig.Client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        rig.Client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Stratos", "1.0"));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://public.test:{server.Port}/");

        // Act
        var result = await GuardedHttp.SendAsync(rig.Client, request, Token);

        // Assert
        result.Value.StatusCode.Should().Be(HttpStatusCode.OK);
        result.Value.Dispose();
    }

    /// <summary>Verifies that the credentials leave with a redirect to another host: the header is dropped there and kept on the same host.</summary>
    [Fact]
    public async Task SendAsync_RedirectToOtherHost_DropsAuthorizationOnlyThere()
    {
        // Arrange
        var port = 0;
        using var server = new LoopbackServer(request => request.Path switch
        {
            "/same" => LoopbackServer.Reply(302, "/same-final"),
            "/other" => LoopbackServer.Reply(302, $"http://other.test:{port}/other-final"),
            _ => LoopbackServer.Reply(200),
        });
        port = server.Port;
        using var rig = Rig.Create(server, host => host == "other.test" ? IPAddress.Parse("203.0.114.20") : IPAddress.Parse("203.0.114.10"));

        // Act
        using var sameHost = Get($"http://public.test:{server.Port}/same");
        using var otherHost = Get($"http://public.test:{server.Port}/other");
        (await GuardedHttp.SendAsync(rig.Client, sameHost, Token)).Value.Dispose();
        (await GuardedHttp.SendAsync(rig.Client, otherHost, Token)).Value.Dispose();

        // Assert
        var byPath = server.Requests.ToDictionary(served => served.Path);
        byPath["/same"].Authorization.Should().Be("Bearer secret");
        byPath["/same-final"].Authorization.Should().Be("Bearer secret");
        byPath["/other"].Authorization.Should().Be("Bearer secret");
        byPath["/other-final"].Host.Should().StartWith("other.test");
        byPath["/other-final"].Authorization.Should().BeNull();

        static HttpRequestMessage Get(string url)
        {
            var message = new HttpRequestMessage(HttpMethod.Get, url);
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "secret");
            return message;
        }
    }

    /// <summary>Verifies that a relative <c>Location</c> is resolved against the address that redirected.</summary>
    [Fact]
    public async Task SendAsync_RelativeLocation_IsResolvedAgainstTheRequestAddress()
    {
        // Arrange
        using var server = new LoopbackServer(request => request.Path == "/a/b"
            ? LoopbackServer.Reply(302, "../final?x=1")
            : LoopbackServer.Reply(200));
        using var rig = Rig.Create(server, _ => IPAddress.Parse("203.0.114.10"));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://public.test:{server.Port}/a/b");

        // Act
        var result = await GuardedHttp.SendAsync(rig.Client, request, Token);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Dispose();
        server.Requests.Select(served => served.Path).Should().Equal("/a/b", "/final?x=1");
    }

    /// <summary>Verifies that a relative request address uses the base address of the client, as the TMDb client does.</summary>
    [Fact]
    public async Task SendAsync_RelativeRequestUri_UsesTheBaseAddress()
    {
        // Arrange
        using var server = new LoopbackServer(_ => LoopbackServer.Reply(200));
        using var rig = Rig.Create(server, _ => IPAddress.Parse("203.0.114.10"));
        rig.Client.BaseAddress = new Uri($"http://public.test:{server.Port}/3/");
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("movie/1", UriKind.Relative));

        // Act
        var result = await GuardedHttp.SendAsync(rig.Client, request, Token);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Dispose();
        server.Requests.Should().ContainSingle().Which.Path.Should().Be("/3/movie/1");
    }

    /// <summary>Verifies the method of the request that follows a redirect: 307 keeps it, 302 turns a POST into a GET.</summary>
    /// <param name="status">The redirect status.</param>
    /// <param name="expectedMethod">The method of the second request.</param>
    [Theory]
    [InlineData(307, "POST")]
    [InlineData(308, "POST")]
    [InlineData(302, "GET")]
    [InlineData(303, "GET")]
    public async Task SendAsync_RedirectOfPost_FollowsWithTheRightMethod(int status, string expectedMethod)
    {
        // Arrange
        using var server = new LoopbackServer(request => request.Path == "/first"
            ? LoopbackServer.Reply(status, "/second")
            : LoopbackServer.Reply(200));
        using var rig = Rig.Create(server, _ => IPAddress.Parse("203.0.114.10"));
        using var request = new HttpRequestMessage(HttpMethod.Post, $"http://public.test:{server.Port}/first")
        {
            Content = new StringContent("hello"),
        };

        // Act
        var result = await GuardedHttp.SendAsync(rig.Client, request, Token);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Dispose();
        server.Requests.Select(served => served.Method).Should().Equal("POST", expectedMethod);
    }

    /// <summary>Verifies that the first allowed address wins, and that refused ones before it are skipped.</summary>
    [Fact]
    public async Task ResolveAllowedAsync_MixedAnswers_PicksTheFirstAllowedAddress()
    {
        // Arrange
        var guard = new GuardedConnect(
            OutboundAddressPolicy.Public,
            (_, _) => Task.FromResult(new[] { IPAddress.Loopback, IPAddress.Parse("10.0.0.1"), IPAddress.Parse("203.0.114.10"), IPAddress.Parse("203.0.114.11") }));

        // Act
        var result = await guard.ResolveAllowedAsync("mixed.test", Token);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(IPAddress.Parse("203.0.114.10"));
    }

    /// <summary>
    /// Verifies the fallback: when the first allowed address refuses the connection, the next allowed one is tried
    /// from the same lookup, IPv4 before IPv6, and a blocked address in between is never contacted.
    /// </summary>
    [Fact]
    public async Task SendAsync_FirstAllowedAddressRefuses_TriesTheNextFromTheSameLookup()
    {
        // Arrange
        using var server = new LoopbackServer(_ => LoopbackServer.Reply(200));
        var lookups = 0;
        var attempts = new List<IPAddress>();
        var guard = new GuardedConnect(
            OutboundAddressPolicy.Public,
            (_, _) =>
            {
                lookups++;
                return Task.FromResult(new[] { IPAddress.Parse("2606:4700:4700::1111"), IPAddress.Loopback, IPAddress.Parse("203.0.114.10"), IPAddress.Parse("203.0.114.11") });
            },
            async (endPoint, cancellationToken) =>
            {
                attempts.Add(endPoint.Address);
                if (!endPoint.Address.Equals(IPAddress.Parse("203.0.114.11")))
                {
                    throw new SocketException((int)SocketError.ConnectionRefused);
                }

                var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                await socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, server.Port), cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            });
        using var client = new HttpClient(GuardedHttp.CreateHandler(guard));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"http://multi.test:{server.Port}/");

        // Act
        var result = await GuardedHttp.SendAsync(client, request, Token);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Dispose();
        lookups.Should().Be(1, "the second address comes from the same lookup");
        attempts.Should().Equal(IPAddress.Parse("203.0.114.10"), IPAddress.Parse("203.0.114.11"));
    }

    /// <summary>Verifies that when every allowed address refuses, the socket error reaches the caller and no blocked address is tried.</summary>
    [Fact]
    public async Task SendAsync_EveryAllowedAddressRefuses_FailsWithoutTryingABlockedAddress()
    {
        // Arrange
        var attempts = new List<IPAddress>();
        var guard = new GuardedConnect(
            OutboundAddressPolicy.Public,
            (_, _) => Task.FromResult(new[] { IPAddress.Loopback, IPAddress.Parse("203.0.114.10") }),
            (endPoint, _) =>
            {
                attempts.Add(endPoint.Address);
                throw new SocketException((int)SocketError.ConnectionRefused);
            });
        using var client = new HttpClient(GuardedHttp.CreateHandler(guard));
        using var request = new HttpRequestMessage(HttpMethod.Get, "http://down.test/");

        // Act
        var act = async () => await GuardedHttp.SendAsync(client, request, Token);

        // Assert
        await act.Should().ThrowAsync<HttpRequestException>();
        attempts.Should().Equal(IPAddress.Parse("203.0.114.10"));
    }

    /// <summary>Verifies that a literal address is checked without asking the resolver.</summary>
    /// <param name="host">The literal host of a URL.</param>
    /// <param name="allowed">Whether <see cref="OutboundAddressPolicy.Public"/> allows it.</param>
    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("10.0.0.1", false)]
    [InlineData("[2606:4700:4700::1111]", true)]
    [InlineData("::1", false)]
    public async Task ResolveAllowedAsync_LiteralAddress_IsCheckedWithoutLookup(string host, bool allowed)
    {
        // Arrange
        var lookups = 0;
        var guard = new GuardedConnect(OutboundAddressPolicy.Public, (_, _) =>
        {
            lookups++;
            return Task.FromResult(Array.Empty<IPAddress>());
        });

        // Act
        var result = await guard.ResolveAllowedAsync(host, Token);

        // Assert
        result.IsSuccess.Should().Be(allowed);
        lookups.Should().Be(0);
    }

    /// <summary>Verifies that a host with no addresses at all is a lookup failure, not a policy decision.</summary>
    [Fact]
    public async Task ResolveAllowedAsync_NoAddresses_ThrowsHostNotFound()
    {
        // Arrange
        var guard = new GuardedConnect(OutboundAddressPolicy.Public, (_, _) => Task.FromResult(Array.Empty<IPAddress>()));

        // Act
        var act = () => guard.ResolveAllowedAsync("nothing.test", Token);

        // Assert
        (await act.Should().ThrowAsync<SocketException>()).Which.SocketErrorCode.Should().Be(SocketError.HostNotFound);
    }

    /// <summary>Verifies that a failure that is not a refused address still surfaces as an exception for the caller to handle.</summary>
    [Fact]
    public async Task SendAsync_ConnectFails_ThrowsHttpRequestException()
    {
        // Arrange
        var guard = new GuardedConnect(
            OutboundAddressPolicy.Public,
            (_, _) => Task.FromResult(new[] { IPAddress.Parse("203.0.114.10") }),
            (_, _) => throw new IOException("unreachable"));
        using var client = new HttpClient(GuardedHttp.CreateHandler(guard));
        using var request = new HttpRequestMessage(HttpMethod.Get, "http://public.test/");

        // Act
        var act = () => GuardedHttp.SendAsync(client, request, Token);

        // Assert
        await act.Should().ThrowAsync<HttpRequestException>();
    }

    /// <summary>A client over the guarded handler whose socket step goes to a loopback server, and a record of what happened.</summary>
    private sealed class Rig : IDisposable
    {
        private Rig(HttpClient client) => Client = client;

        public HttpClient Client { get; }

        public List<string> Resolved { get; } = [];

        public List<IPEndPoint> Connected { get; } = [];

        public static Rig Create(LoopbackServer server, Func<string, IPAddress> resolve, bool trustServerCertificate = false)
        {
            Rig? rig = null;
            var guard = new GuardedConnect(
                OutboundAddressPolicy.Public,
                (host, _) =>
                {
                    rig!.Resolved.Add(host);
                    return Task.FromResult(new[] { resolve(host) });
                },
                async (endPoint, cancellationToken) =>
                {
                    rig!.Connected.Add(endPoint);
                    var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                    await socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, server.Port), cancellationToken);
                    return new NetworkStream(socket, ownsSocket: true);
                });
            var handler = GuardedHttp.CreateHandler(guard);
            if (trustServerCertificate)
            {
                // Pinned to the test server's own certificate; nothing else would be trusted.
                handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, _, _) =>
                    certificate?.GetCertHashString() == LoopbackServer.CertificateThumbprint;
            }

            rig = new Rig(new HttpClient(handler));
            return rig;
        }

        public void Dispose() => Client.Dispose();
    }
}
