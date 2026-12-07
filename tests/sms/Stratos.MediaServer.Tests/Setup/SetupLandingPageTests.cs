// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Setup;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Setup;

/// <summary>
/// Tests the page a scanned setup QR code opens (AUTH-08.4) through the real host on SQLite: only while the server has no
/// account and only on the media port, nothing loaded from elsewhere, and the setup code never in what the server sends.
/// </summary>
public sealed partial class SetupLandingPageTests
{
    private const string PageUrl = "/setup";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Verifies that a new server answers the page to a caller on its home network as HTML that is never cached, sends no
    /// <c>Referer</c>, allows nothing but its own inline style and script, and does not hold the setup code.
    /// </summary>
    [Fact]
    public async Task Get_NewServer_ServesThePageWithStrictHeadersAndWithoutTheCode()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartMigratedAsync(host);
        var code = running.App.Services.GetRequiredService<SetupCode>();
        code.Announce();

        // Act
        using var response = await running.Client.GetAsync(PageUrl, Cancel);
        var body = await response.Content.ReadAsStringAsync(Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        response.Headers.GetValues("Referrer-Policy").Should().Equal("no-referrer");
        var csp = response.Headers.GetValues("Content-Security-Policy").Should().ContainSingle().Subject;
        csp.Should().StartWith("default-src 'none';").And.Contain("frame-ancestors 'none'").And.NotContain("'unsafe-inline'").And.NotContain("http");
        body.Should().Contain("<script>").And.Contain("history.replaceState");
        body.Should().NotContain(ReadCode(code)).And.NotContain(Format(ReadCode(code)));
        body.Should().NotContainAny("src=", "http://", "https://", "play.google");
    }

    /// <summary>Verifies that the hashes in the page's CSP are those of its inline style and script, so a browser runs them and nothing else.</summary>
    [Fact]
    public async Task Get_NewServer_CspHashesMatchTheInlineStyleAndScript()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartMigratedAsync(host);

        // Act
        using var response = await running.Client.GetAsync(PageUrl, Cancel);
        var body = await response.Content.ReadAsStringAsync(Cancel);
        var csp = response.Headers.GetValues("Content-Security-Policy").Single();

        // Assert
        var script = ScriptPattern().Match(body).Groups[1].Value;
        var style = StylePattern().Match(body).Groups[1].Value;
        script.Should().NotBeEmpty();
        style.Should().NotBeEmpty();
        csp.Should().Contain($"script-src '{Hash(script)}';").And.Contain($"style-src '{Hash(style)}';");
    }

    /// <summary>Verifies that the page follows the caller's language.</summary>
    [Fact]
    public async Task Get_CroatianBrowser_ServesTheCroatianPage()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartMigratedAsync(host);
        using var request = new HttpRequestMessage(HttpMethod.Get, PageUrl);
        request.Headers.AcceptLanguage.ParseAdd("hr-HR,hr;q=0.9");

        // Act
        using var response = await running.Client.SendAsync(request, Cancel);
        var body = await response.Content.ReadAsStringAsync(Cancel);

        // Assert
        body.Should().Contain("<html lang=\"hr\">").And.Contain("Postavite ovaj Stratos poslužitelj");
    }

    /// <summary>Verifies that the store links stay off by default and appear, as links only, when the setting turns them on.</summary>
    [Fact]
    public async Task Get_StoreLinksEnabled_LinksToTheStorePage()
    {
        // Arrange
        using var host = TestHost.Create("--Stratos:Setup:StoreLinksEnabled=true");
        await using var running = await StartMigratedAsync(host);

        // Act
        var body = await running.Client.GetStringAsync(PageUrl, Cancel);

        // Assert
        body.Should().Contain($"data-store=\"{WebUtility.HtmlEncode(SetupLandingPage.StoreUrl)}\"")
            .And.Contain($"href=\"{WebUtility.HtmlEncode(SetupLandingPage.StoreUrl)}\"")
            .And.NotContain("src=");
    }

    /// <summary>
    /// Verifies that a caller outside the home network, while remote setup is off, gets only a sentence saying where the
    /// setup works: no script and no button (the setup API refuses that caller anyway, NET1-04).
    /// </summary>
    [Fact]
    public async Task Get_RemoteCallerWithoutRemoteSetup_SaysHomeNetworkOnlyWithoutScript()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartMigratedAsync(host);
        using var request = new HttpRequestMessage(HttpMethod.Get, PageUrl);
        request.Headers.Add("X-Forwarded-For", "203.0.113.7");

        // Act
        using var response = await running.Client.SendAsync(request, Cancel);
        var body = await response.Content.ReadAsStringAsync(Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.Should().Contain("home network only").And.NotContain("<script").And.NotContain("id=app");
    }

    /// <summary>Verifies that once the server has its account the page answers exactly what an unknown path answers (SEC-08.1).</summary>
    [Fact]
    public async Task Get_AfterSetup_AnswersThePlainNotFound()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartMigratedAsync(host);
        (await running.Client.PostAsJsonAsync("/api/v1/setup/admin", Request(), StratosJson.Options, Cancel)).StatusCode.Should().Be(HttpStatusCode.Created);

        // Act
        using var page = await running.Client.GetAsync(PageUrl, Cancel);
        using var unknown = await running.Client.GetAsync("/no-such-page", Cancel);

        // Assert
        page.StatusCode.Should().Be(HttpStatusCode.NotFound);
        page.Content.Headers.ContentType!.ToString().Should().Be(unknown.Content.Headers.ContentType!.ToString());
        (await page.Content.ReadAsStringAsync(Cancel)).Should().Be("Not Found").And.Be(await unknown.Content.ReadAsStringAsync(Cancel));
    }

    /// <summary>Verifies that the administration port does not serve the page, even before the setup (D-37: it is the media port's page).</summary>
    [Fact]
    public async Task Get_AdministrationPort_AnswersNotFound()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartMigratedAsync(host);
        var port = running.App.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value.HttpPort;
        using var admin = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };

        // Act
        using var response = await admin.GetAsync(PageUrl, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync(Cancel)).Should().NotContain("<script");
    }

    /// <summary>Verifies that the page answers HEAD without a body, like the other pages of the server.</summary>
    [Fact]
    public async Task Head_NewServer_AnswersWithoutBody()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await StartMigratedAsync(host);
        using var request = new HttpRequestMessage(HttpMethod.Head, PageUrl);

        // Act
        using var response = await running.Client.SendAsync(request, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsByteArrayAsync(Cancel)).Should().BeEmpty();
    }

    private static string ReadCode(SetupCode code) => code.Code.Replace("-", string.Empty, StringComparison.Ordinal);

    private static string Format(string code) => $"{code[..4]}-{code[4..8]}-{code[8..]}";

    private static string Hash(string inline) => "sha256-" + Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(inline)));

    private static SetupAdminRequest Request() =>
        new("ana@example.test", "Zelena-Jabuka-2026!", "Ana", "Europe/Zagreb", TimeFormat.TwentyFourHour, DateFormat.DayMonthYear, "hr", "en-GB");

    private static async Task<RunningHost> StartMigratedAsync(TestHost host)
    {
        var running = await host.StartAsync(cancellationToken: Cancel);
        await StratosHost.MigrateAsync(running.App, Cancel);
        return running;
    }

    [GeneratedRegex("<script>(.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex ScriptPattern();

    [GeneratedRegex("<style>(.*?)</style>", RegexOptions.Singleline)]
    private static partial Regex StylePattern();
}
