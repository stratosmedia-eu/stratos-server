// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.AdminListener;

namespace Stratos.MediaServer.Tests.WebApp;

/// <summary>
/// The built-in web client at <c>/web</c> (TVW-08, D-44): index and route fallback, caching of hashed files, the switch,
/// the administration port, and the server's plain 404 for everything else.
/// </summary>
public sealed class WebAppHostingTests : IDisposable
{
    private const string Index = "<!doctype html><title>Stratos</title><script type=\"module\" src=\"./assets/index-abc123.js\"></script>";
    private readonly List<TestHost> _hosts = [];
    private readonly string _appDir = Path.Combine(Path.GetTempPath(), "stratos-tests", "web-" + Guid.CreateVersion7().ToString("N"));

    /// <summary>Writes a small build: index and a hashed script and style sheet.</summary>
    public WebAppHostingTests()
    {
        Directory.CreateDirectory(Path.Combine(_appDir, "assets"));
        File.WriteAllText(Path.Combine(_appDir, "index.html"), Index);
        File.WriteAllText(Path.Combine(_appDir, "assets", "index-abc123.js"), "console.log(1);");
        File.WriteAllText(Path.Combine(_appDir, "assets", "index-def456.css"), "body{}");
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var host in _hosts)
        {
            host.Dispose();
        }

        if (Directory.Exists(_appDir))
        {
            Directory.Delete(_appDir, recursive: true);
        }
    }

    /// <summary>"/web" redirects to "/web/", so the build's relative URLs resolve below it.</summary>
    [Fact]
    public async Task Get_WebWithoutSlash_RedirectsToSlash()
    {
        await using var running = await StartAsync();

        var response = await running.Client.GetAsync("/web", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.RequestMessage!.RequestUri!.AbsolutePath.Should().Be("/web/");
        (await response.Content.ReadAsStringAsync(Ct)).Should().Be(Index);
    }

    /// <summary>The index is revalidated on every visit and carries a policy that allows only the server's own origin for scripts.</summary>
    [Fact]
    public async Task Get_Root_ServesIndexWithoutLongCachingAndWithAPolicy()
    {
        await using var running = await StartAsync();

        var response = await running.Client.GetAsync("/web/", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        response.Headers.CacheControl!.NoCache.Should().BeTrue();
        var policy = response.Headers.GetValues("Content-Security-Policy").Single();
        policy.Should().Contain("script-src 'self'").And.Contain("frame-ancestors 'none'");
        policy.Should().NotContain("cdn").And.NotContain("googleapis");
        policy.Should().Contain("connect-src 'self';", "the page may talk to its own server only, so an injected script cannot send the access token away (L4)");
        policy.Should().NotContain("http:").And.NotContain("https:").And.NotContain("ws:").And.NotContain("wss:");
        response.Headers.GetValues("X-Frame-Options").Should().Equal("DENY");
    }

    /// <summary>A file with a content hash in its name is cached for a year; nothing else is.</summary>
    [Theory]
    [InlineData("/web/assets/index-abc123.js", "text/javascript")]
    [InlineData("/web/assets/index-def456.css", "text/css")]
    public async Task Get_HashedFile_IsCachedForever(string path, string contentType)
    {
        await using var running = await StartAsync();

        var response = await running.Client.GetAsync(path, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be(contentType);
        response.Headers.CacheControl!.MaxAge.Should().Be(TimeSpan.FromDays(365));
        response.Headers.CacheControl.ToString().Should().Contain("immutable");
    }

    /// <summary>A route of the app (no extension, no file) gets index.html, so deep links and reloads work.</summary>
    [Fact]
    public async Task Get_AppRoute_FallsBackToIndex()
    {
        await using var running = await StartAsync();

        var response = await running.Client.GetAsync("/web/library/42", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(Ct)).Should().Be(Index);
    }

    /// <summary>A file name that is not in the build ends in the server's one plain 404, as for any unknown path (SEC-08).</summary>
    [Fact]
    public async Task Get_MissingFile_AnswersThePlainNotFound()
    {
        await using var running = await StartAsync();

        var response = await running.Client.GetAsync("/web/assets/nothing-123.js", Ct);
        var unknown = await running.Client.GetAsync("/nothing/here.js", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync(Ct)).Should().Be(await unknown.Content.ReadAsStringAsync(Ct));
        response.Content.Headers.ContentType.Should().Be(unknown.Content.Headers.ContentType);
    }

    /// <summary>Path tricks never leave the build folder.</summary>
    [Theory]
    [InlineData("/web/..%2f..%2fappsettings.json")]
    [InlineData("/web/%2e%2e/%2e%2e/etc/passwd")]
    public async Task Get_Traversal_IsNotServed(string path)
    {
        await using var running = await StartAsync();

        var response = await running.Client.GetAsync(path, Ct);

        (await response.Content.ReadAsStringAsync(Ct)).Should().NotBe("{").And.NotContain("root:");
        response.Headers.CacheControl?.ToString().Should().NotContain("immutable");
    }

    /// <summary>Only GET and HEAD.</summary>
    [Fact]
    public async Task Post_Web_IsRefused()
    {
        await using var running = await StartAsync();

        var response = await running.Client.PostAsync("/web/", new StringContent(string.Empty), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
    }

    /// <summary>With <c>Web:Enabled=false</c> the client is gone: <c>/web</c> answers like any unknown path.</summary>
    [Fact]
    public async Task Get_SwitchedOff_AnswersNotFound()
    {
        await using var running = await StartAsync("--Web:Enabled=false");

        var response = await running.Client.GetAsync("/web/", Ct);
        var index = await running.Client.GetAsync("/web/index.html", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        index.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>A build folder that does not exist answers 404 and does not stop the server.</summary>
    [Fact]
    public async Task Get_NoBuildFolder_AnswersNotFound()
    {
        var host = TestHost.Create([$"--Stratos:WebAppDir={Path.Combine(_appDir, "missing")}"]);
        _hosts.Add(host);
        await using var running = await host.StartAsync(cancellationToken: Ct);
        await StratosHost.MigrateAsync(running.App, Ct);

        var response = await running.Client.GetAsync("/web/", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>The administration port never serves the client (D-37).</summary>
    [Fact]
    public async Task Get_OnTheAdministrationPort_AnswersNotFound()
    {
        await using var running = await StartAsync();
        using var admin = new HttpClient
        {
            BaseAddress = new Uri($"http://127.0.0.1:{running.App.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value.HttpPort}"),
        };

        var response = await admin.GetAsync("/web/", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private async Task<RunningHost> StartAsync(params string[] extraArgs)
    {
        var host = TestHost.Create([$"--Stratos:WebAppDir={_appDir}", .. extraArgs]);
        _hosts.Add(host);
        var running = await host.StartAsync(cancellationToken: Ct);
        await StratosHost.MigrateAsync(running.App, Ct);
        return running;
    }
}
