// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>
/// Tests the webOS probe (TVW-S0): a test page on the compat port that reports what a TV can do to the log. It exists
/// only while <c>Plugins:jellyfin_compat:WebOsProbe</c> is on, and it is anonymous, bounded and rate-limited.
/// </summary>
public sealed class JellyfinWebOsProbeTests
{
    private const string ProbeSwitch = "--Plugins:jellyfin_compat:WebOsProbe=true";
    private const string LogCategory = "Stratos.Plugin.JellyfinCompat.WebOsProbe";
    private const int MaxReportBytes = 8 * 1024;
    private const int MaxLogValueLength = 200;
    private const string Report = "{\"report\":\"load\",\"userAgent\":\"Mozilla/5.0 (Web0S)\",\"playback\":{\"HLS\":\"probably\"}}";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that with the switch off the probe routes do not exist: every one answers 404, as an unknown route does.</summary>
    /// <param name="method">The HTTP method of the route.</param>
    /// <param name="path">The probe route.</param>
    [Theory]
    [InlineData("GET", "/web/manifest.json")]
    [InlineData("GET", "/web/probe.html")]
    [InlineData("POST", "/web/probe-report")]
    public async Task ProbeRoute_SwitchOff_IsNotFound(string method, string path)
    {
        // Arrange
        await using var server = await ProbeServer.StartAsync();
        using var request = new HttpRequestMessage(new HttpMethod(method), path) { Content = Json(Report) };

        // Act
        using var response = await server.Compat.SendAsync(request, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies that the wrapper's manifest names the probe page as its start page, and that it is served as JSON.</summary>
    [Fact]
    public async Task Manifest_SwitchOn_NamesTheProbePage()
    {
        // Arrange
        await using var server = await ProbeServer.StartAsync(ProbeSwitch);

        // Act
        using var response = await server.Compat.GetAsync(new Uri("/web/manifest.json", UriKind.Relative), Cancel);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        json.RootElement.GetProperty("name").GetString().Should().Be("Stratos probe");
        json.RootElement.GetProperty("start_url").GetString().Should().Be("probe.html");
    }

    /// <summary>Verifies that the probe page is served as HTML, anonymously, and that it sends its reports to the probe route.</summary>
    [Fact]
    public async Task Page_SwitchOn_IsServedAsHtml()
    {
        // Arrange
        await using var server = await ProbeServer.StartAsync(ProbeSwitch);

        // Act
        using var response = await server.Compat.GetAsync(new Uri("/web/probe.html", UriKind.Relative), Cancel);
        var html = await response.Content.ReadAsStringAsync(Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        html.Should().Contain("Connected to Stratos").And.Contain("/web/probe-report").And.Contain("/System/Info/Public");
    }

    /// <summary>
    /// Verifies that the page is plain ES5, which the old webOS browsers run: none of the syntax they lack appears in it.
    /// </summary>
    [Fact]
    public async Task Page_SwitchOn_HasNoEs6Syntax()
    {
        // Arrange
        await using var server = await ProbeServer.StartAsync(ProbeSwitch);

        // Act
        var html = await server.Compat.GetStringAsync(new Uri("/web/probe.html", UriKind.Relative), Cancel);

        // Assert
        foreach (var token in new[] { "=>", "let ", "const ", "`", "fetch(", "Promise" })
        {
            html.Should().NotContain(token, $"ES5 only: the page must not use '{token}'");
        }
    }

    /// <summary>Verifies that a valid report is answered with 204 and its facts reach the log under the probe's category.</summary>
    [Fact]
    public async Task Report_Valid_Returns204AndLogsTheFacts()
    {
        // Arrange
        using var logs = new CollectingLoggerProvider();
        await using var server = await ProbeServer.StartAsync(ProbeSwitch, logs);

        // Act
        using var response = await server.Compat.PostAsync(new Uri("/web/probe-report", UriKind.Relative), Json(Report), Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var entry = logs.Entries.Should().ContainSingle(log => log.Category == LogCategory && log.Message.StartsWith("webOS probe report", StringComparison.Ordinal)).Subject;
        entry.Level.Should().Be(LogLevel.Information);
        entry.Message.Should().Contain("report=load").And.Contain("userAgent=Mozilla/5.0 (Web0S)").And.Contain("playback.HLS=probably");
    }

    /// <summary>Verifies that control characters are removed from the logged text and that each value is cut to the log limit.</summary>
    [Fact]
    public async Task Report_ControlCharactersAndLongValue_AreCleanedBeforeLogging()
    {
        // Arrange
        using var logs = new CollectingLoggerProvider();
        await using var server = await ProbeServer.StartAsync(ProbeSwitch, logs);
        var body = "{\"userAgent\":\"a\\nb\\u0007" + new string('x', 300) + "\"}";

        // Act
        using var response = await server.Compat.PostAsync(new Uri("/web/probe-report", UriKind.Relative), Json(body), Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var entry = logs.Entries.Should().ContainSingle(log => log.Category == LogCategory && log.Level == LogLevel.Information).Subject;
        entry.Message.Should().EndWith("userAgent=ab" + new string('x', MaxLogValueLength - 2));
        entry.Message.Should().NotContain("\n").And.NotContain("\u0007");
    }

    /// <summary>
    /// Verifies that the line and paragraph separators (U+2028, U+2029), which are no control characters but break lines in
    /// log viewers, are removed from the logged text, so a report cannot forge a log line (SEC-R4, L1).
    /// </summary>
    [Fact]
    public async Task Report_LineSeparators_AreCleanedBeforeLogging()
    {
        // Arrange
        using var logs = new CollectingLoggerProvider();
        await using var server = await ProbeServer.StartAsync(ProbeSwitch, logs);
        const string Body = "{\"stage\":\"boot\\u2028[INF] Forged\\u2029line\"}";

        // Act
        using var response = await server.Compat.PostAsync(new Uri("/web/probe-report", UriKind.Relative), Json(Body), Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var entry = logs.Entries.Should().ContainSingle(log => log.Category == LogCategory && log.Level == LogLevel.Information).Subject;
        entry.Message.Should().EndWith("stage=boot[INF] Forgedline");
        entry.Message.Should().NotContain("\u2028").And.NotContain("\u2029");
    }

    /// <summary>Verifies that a report above the size limit is answered with 413 and is not logged.</summary>
    [Fact]
    public async Task Report_TooLarge_Returns413()
    {
        // Arrange
        using var logs = new CollectingLoggerProvider();
        await using var server = await ProbeServer.StartAsync(ProbeSwitch, logs);
        var body = "{\"padding\":\"" + new string('a', MaxReportBytes + 1) + "\"}";

        // Act
        using var response = await server.Compat.PostAsync(new Uri("/web/probe-report", UriKind.Relative), Json(body), Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        logs.Entries.Should().NotContain(log => log.Category == LogCategory && log.Message.StartsWith("webOS probe report", StringComparison.Ordinal));
    }

    /// <summary>Verifies that a body that is not a JSON object is answered with 400.</summary>
    /// <param name="body">The body as sent.</param>
    [Theory]
    [InlineData("{not json")]
    [InlineData("")]
    [InlineData("[1,2,3]")]
    public async Task Report_Malformed_Returns400(string body)
    {
        // Arrange
        await using var server = await ProbeServer.StartAsync(ProbeSwitch);

        // Act
        using var response = await server.Compat.PostAsync(new Uri("/web/probe-report", UriKind.Relative), Json(body), Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>Verifies that a report that is not sent as JSON is refused with 415.</summary>
    [Fact]
    public async Task Report_NotJson_Returns415()
    {
        // Arrange
        await using var server = await ProbeServer.StartAsync(ProbeSwitch);
        using var content = new StringContent(Report, Encoding.UTF8, "text/plain");

        // Act
        using var response = await server.Compat.PostAsync(new Uri("/web/probe-report", UriKind.Relative), content, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
    }

    /// <summary>Verifies that the report route stops a remote address after five reports in a minute.</summary>
    [Fact]
    public async Task Report_SixthInAMinute_IsRateLimited()
    {
        // Arrange
        await using var server = await ProbeServer.StartAsync(ProbeSwitch);

        // Act
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++)
        {
            using var response = await server.Compat.PostAsync(new Uri("/web/probe-report", UriKind.Relative), Json(Report), Cancel);
            statuses.Add(response.StatusCode);
        }

        // Assert
        statuses.Take(5).Should().AllBeEquivalentTo(HttpStatusCode.NoContent);
        statuses[5].Should().Be(HttpStatusCode.TooManyRequests);
    }

    /// <summary>Verifies that the probe exists on the compat port only: the native port does not answer it.</summary>
    [Fact]
    public async Task ProbeRoute_NativePort_IsNotFound()
    {
        // Arrange
        await using var server = await ProbeServer.StartAsync(ProbeSwitch);

        // Act
        using var manifest = await server.Native.GetAsync(new Uri("/web/manifest.json", UriKind.Relative), Cancel);
        using var page = await server.Native.GetAsync(new Uri("/web/probe.html", UriKind.Relative), Cancel);

        // Assert
        manifest.StatusCode.Should().Be(HttpStatusCode.NotFound);
        page.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies that a server started with the probe on warns once at start, and that one started without it does not.</summary>
    /// <param name="probeOn">Whether the probe switch is on.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Start_ProbeSwitch_WarnsOnlyWhenOn(bool probeOn)
    {
        // Arrange
        using var logs = new CollectingLoggerProvider();

        // Act
        await using var server = await ProbeServer.StartAsync(probeOn ? ProbeSwitch : null, logs);

        // Assert
        var warnings = logs.Entries.Where(log => log.Category == LogCategory && log.Level == LogLevel.Warning).ToArray();
        if (probeOn)
        {
            warnings.Should().ContainSingle().Which.Message.Should().StartWith("Plugins:jellyfin_compat:WebOsProbe is on");
        }
        else
        {
            warnings.Should().BeEmpty();
        }
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    /// <summary>A server that listens on two loopback ports, the second one being the compat port.</summary>
    private sealed class ProbeServer : IAsyncDisposable
    {
        private readonly TestHost _host;
        private readonly RunningHost _running;

        private ProbeServer(TestHost host, RunningHost running, int compatPort)
        {
            _host = host;
            _running = running;
            Compat = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{compatPort}") };
        }

        /// <summary>Gets a client for the compat port.</summary>
        public HttpClient Compat { get; }

        /// <summary>Gets a client for the native port.</summary>
        public HttpClient Native => _running.Client;

        /// <summary>Starts a host with the compat plugin on its own port.</summary>
        /// <param name="extraArg">An extra command-line argument, or <c>null</c>.</param>
        /// <param name="logs">A provider that keeps the log, or <c>null</c>.</param>
        /// <returns>The running server.</returns>
        public static async Task<ProbeServer> StartAsync(string? extraArg = null, ILoggerProvider? logs = null)
        {
            var args = new List<string>
            {
                "--urls=http://127.0.0.1:0;http://127.0.0.1:0",
                $"--Plugins:jellyfin_compat:HttpPort={TestHost.DynamicCompatPortMarker}",
            };
            if (extraArg is not null)
            {
                args.Add(extraArg);
            }

            var host = TestHost.Create(args.ToArray());
            if (logs is not null)
            {
                host.Builder.Logging.AddProvider(logs);
            }

            var running = await host.StartAsync(cancellationToken: Cancel);
            var compatPort = new Uri(running.App.Urls.ElementAt(^2)).Port;
            return new ProbeServer(host, running, compatPort);
        }

        /// <summary>Stops both clients and the host.</summary>
        public async ValueTask DisposeAsync()
        {
            Compat.Dispose();
            await _running.DisposeAsync();
            _host.Dispose();
        }
    }
}
