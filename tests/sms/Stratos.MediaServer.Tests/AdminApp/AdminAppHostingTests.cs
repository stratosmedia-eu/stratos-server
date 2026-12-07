// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Tests.Auth;

namespace Stratos.MediaServer.Tests.AdminApp;

/// <summary>
/// The browser admin app at <c>/admin</c> (SSM-01.2): index and route fallback, pre-compressed files, content types,
/// caching, and nothing outside the app folder.
/// </summary>
public sealed class AdminAppHostingTests : IDisposable
{
    private const string Index = "<!doctype html><title>Stratos Server Manager</title>";
    private readonly List<TestHost> _hosts = [];
    private readonly string _appDir = Path.Combine(Path.GetTempPath(), "stratos-tests", "admin-" + Guid.CreateVersion7().ToString("N"));

    /// <summary>Writes a small publish output: index, a hashed package with a .wasm and its .br/.gz, and the manifest.</summary>
    public AdminAppHostingTests()
    {
        Directory.CreateDirectory(Path.Combine(_appDir, "package_abc123"));
        File.WriteAllText(Path.Combine(_appDir, "index.html"), Index);
        File.WriteAllText(Path.Combine(_appDir, "manifest.webmanifest"), "{\"start_url\":\"./\"}");
        File.WriteAllBytes(Path.Combine(_appDir, "package_abc123", "app.wasm"), Encoding.ASCII.GetBytes("plain-wasm"));
        File.WriteAllBytes(Path.Combine(_appDir, "package_abc123", "app.wasm.br"), Encoding.ASCII.GetBytes("brotli"));
        File.WriteAllBytes(Path.Combine(_appDir, "package_abc123", "app.wasm.gz"), Encoding.ASCII.GetBytes("gzip"));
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

    /// <summary>"/admin" redirects to "/admin/", so the app's relative URLs resolve below it.</summary>
    [Fact]
    public async Task Get_AdminWithoutSlash_RedirectsToSlash()
    {
        await using var running = await StartAsync(_appDir);

        var response = await running.Client.GetAsync("/admin", Ct);

        // The test client follows redirects: the answer comes from /admin/.
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.RequestMessage!.RequestUri!.AbsolutePath.Should().Be("/admin/");
        (await response.Content.ReadAsStringAsync(Ct)).Should().Be(Index);
    }

    /// <summary>The root serves index.html, revalidated on every visit, with the server's security headers.</summary>
    [Fact]
    public async Task Get_Root_ServesIndexWithoutLongCaching()
    {
        await using var running = await StartAsync(_appDir);

        var response = await running.Client.GetAsync("/admin/", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        response.Headers.CacheControl!.NoCache.Should().BeTrue();
        response.Headers.GetValues("X-Frame-Options").Should().Equal("DENY");
        (await response.Content.ReadAsStringAsync(Ct)).Should().Be(Index);
    }

    /// <summary>A route of the app (no extension, no file) gets index.html, so deep links and reloads work.</summary>
    [Fact]
    public async Task Get_AppRoute_FallsBackToIndex()
    {
        await using var running = await StartAsync(_appDir);

        var response = await running.Client.GetAsync("/admin/Libraries/Edit", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(Ct)).Should().Be(Index);
    }

    /// <summary>A missing file with an extension is a 404, not the index.</summary>
    [Fact]
    public async Task Get_MissingFile_IsNotFound()
    {
        await using var running = await StartAsync(_appDir);

        var response = await running.Client.GetAsync("/admin/package_abc123/missing.js", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>A browser that accepts Brotli gets the .br file with Content-Encoding, the wasm type, Vary, and revalidation.</summary>
    [Fact]
    public async Task Get_WasmAcceptingBrotli_ServesBrotliVariant()
    {
        await using var running = await StartAsync(_appDir);

        var response = await GetAsync(running, "/admin/package_abc123/app.wasm", "gzip, deflate, br");

        (await response.Content.ReadAsStringAsync(Ct)).Should().Be("brotli");
        response.Content.Headers.ContentEncoding.Should().Equal("br");
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/wasm");
        response.Headers.Vary.Should().Contain("Accept-Encoding");
        response.Headers.CacheControl!.NoCache.Should().BeTrue();
        response.Headers.ETag.Should().NotBeNull();
    }

    /// <summary>
    /// A file the browser has is answered 304, so revalidating every file stays cheap. Nothing is "immutable":
    /// Uno's package folder keeps its name across publishes while its contents change.
    /// </summary>
    [Fact]
    public async Task Get_WithMatchingETag_IsNotModified()
    {
        await using var running = await StartAsync(_appDir);
        var first = await GetAsync(running, "/admin/package_abc123/app.wasm", "br");

        using var request = new HttpRequestMessage(HttpMethod.Get, "/admin/package_abc123/app.wasm");
        request.Headers.AcceptEncoding.Add(StringWithQualityHeaderValue.Parse("br"));
        request.Headers.IfNoneMatch.Add(first.Headers.ETag!);
        var second = await running.Client.SendAsync(request, Ct);

        second.StatusCode.Should().Be(HttpStatusCode.NotModified);
    }

    /// <summary>A changed file gets a new ETag, so a browser holding the old one gets the new content.</summary>
    [Fact]
    public async Task Get_FileChanged_HasNewETag()
    {
        await using var running = await StartAsync(_appDir);
        var before = await running.Client.GetAsync("/admin/index.html", Ct);

        await File.WriteAllTextAsync(Path.Combine(_appDir, "index.html"), Index + "<!-- republished -->", Ct);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/admin/index.html");
        request.Headers.IfNoneMatch.Add(before.Headers.ETag!);
        var after = await running.Client.SendAsync(request, Ct);

        after.StatusCode.Should().Be(HttpStatusCode.OK);
        after.Headers.ETag.Should().NotBe(before.Headers.ETag);
    }

    /// <summary>gzip is the second choice; a refused encoding (q=0) is never sent.</summary>
    [Fact]
    public async Task Get_WasmAcceptingGzipOnly_ServesGzipVariant()
    {
        await using var running = await StartAsync(_appDir);

        var response = await GetAsync(running, "/admin/package_abc123/app.wasm", "gzip, br;q=0");

        (await response.Content.ReadAsStringAsync(Ct)).Should().Be("gzip");
        response.Content.Headers.ContentEncoding.Should().Equal("gzip");
    }

    /// <summary>Without Accept-Encoding the plain file is sent, still with Vary so caches keep the variants apart.</summary>
    [Fact]
    public async Task Get_WasmWithoutAcceptEncoding_ServesPlainFile()
    {
        await using var running = await StartAsync(_appDir);

        var response = await GetAsync(running, "/admin/package_abc123/app.wasm", acceptEncoding: null);

        (await response.Content.ReadAsStringAsync(Ct)).Should().Be("plain-wasm");
        response.Content.Headers.ContentEncoding.Should().BeEmpty();
        response.Headers.Vary.Should().Contain("Accept-Encoding");
    }

    /// <summary>The PWA manifest has its own media type.</summary>
    [Fact]
    public async Task Get_Manifest_HasManifestType()
    {
        await using var running = await StartAsync(_appDir);

        var response = await running.Client.GetAsync("/admin/manifest.webmanifest", Ct);

        response.Content.Headers.ContentType!.MediaType.Should().Be("application/manifest+json");
    }

    /// <summary>An encoded ".." cannot reach a file outside the app folder.</summary>
    [Fact]
    public async Task Get_TraversalOutsideTheFolder_IsNotFound()
    {
        var secret = Path.Combine(Path.GetDirectoryName(_appDir)!, Path.GetFileName(_appDir) + "-secret.txt");
        await File.WriteAllTextAsync(secret, "secret", Ct);
        try
        {
            await using var running = await StartAsync(_appDir);

            var response = await running.Client.GetAsync($"/admin/%2e%2e/{Path.GetFileName(secret)}", Ct);

            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
        finally
        {
            File.Delete(secret);
        }
    }

    /// <summary>Only GET and HEAD are served.</summary>
    [Fact]
    public async Task Post_AdminAppFile_IsMethodNotAllowed()
    {
        await using var running = await StartAsync(_appDir);

        var response = await running.Client.PostAsync("/admin/index.html", new StringContent(string.Empty), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
    }

    /// <summary>A server without the app folder answers 404 at /admin and still serves the API.</summary>
    [Fact]
    public async Task Get_AppNotInstalled_IsNotFound()
    {
        await using var running = await StartAsync(Path.Combine(_appDir, "does-not-exist"));

        var admin = await running.Client.GetAsync("/admin/", Ct);
        var api = await running.Client.GetAsync("/api/v1/system/info", Ct);

        admin.StatusCode.Should().Be(HttpStatusCode.NotFound);
        api.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// Verifies the first-run switch (ADMNET-01c, D-37): once the server has its admin, <c>/admin</c> is gone from the
    /// media port, and on the administration port it stays off unless the configuration switches it on.
    /// </summary>
    /// <param name="webAppEnabled">The value of <c>Stratos:Admin:WebAppEnabled</c>.</param>
    /// <param name="expectedOnAdminPort">What the administration port answers after setup.</param>
    [Theory]
    [InlineData(false, HttpStatusCode.NotFound)]
    [InlineData(true, HttpStatusCode.OK)]
    public async Task Get_AfterSetup_MediaPortClosedAdminPortByConfiguration(bool webAppEnabled, HttpStatusCode expectedOnAdminPort)
    {
        // Arrange
        await using var running = await StartAsync(_appDir, $"--Stratos:Admin:WebAppEnabled={webAppEnabled}");
        using var adminPort = AdminPortClient(running);
        using var beforeOnMedia = await running.Client.GetAsync("/admin/", Ct);
        using var beforeOnAdmin = await adminPort.GetAsync("/admin/", Ct);
        await running.SignInAsAdminAsync(Ct);
        var door = running.App.Services.GetRequiredService<AdminPath>();
        await door.SetAsync("test-door-1", Ct);
        var chosen = await door.GetAsync(Ct);

        // Act
        using var afterOnMedia = await running.Client.GetAsync($"/{chosen}/", Ct);
        using var afterOnAdmin = await adminPort.GetAsync($"/{chosen}/", Ct);
        using var wellKnownOnAdmin = await adminPort.GetAsync("/admin/", Ct);

        // Assert
        beforeOnMedia.StatusCode.Should().Be(HttpStatusCode.OK);
        beforeOnAdmin.StatusCode.Should().Be(HttpStatusCode.OK);
        afterOnMedia.StatusCode.Should().Be(HttpStatusCode.NotFound);
        afterOnAdmin.StatusCode.Should().Be(expectedOnAdminPort);
        wellKnownOnAdmin.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// Verifies ADMNET-01g.3: with <c>AllowRemote</c> on, a caller from outside the home network gets the admin app on the
    /// administration port only while the admin app's switch is on; the home network gets it either way.
    /// </summary>
    /// <param name="switchOn">The admin app's remote-administration switch.</param>
    /// <param name="expectedFromOutside">What an outside caller gets.</param>
    [Theory]
    [InlineData(false, HttpStatusCode.NotFound)]
    [InlineData(true, HttpStatusCode.OK)]
    public async Task Get_AllowRemoteOutsideCaller_NeedsTheSwitch(bool switchOn, HttpStatusCode expectedFromOutside)
    {
        // Arrange
        await using var running = await StartAsync(_appDir, "--Stratos:Admin:WebAppEnabled=true", "--Stratos:Admin:AllowRemote=true");
        await running.SignInAsAdminAsync(Ct);
        await running.App.Services.GetRequiredService<RemoteAdminSwitch>().SetAsync(switchOn, Ct);
        var door = running.App.Services.GetRequiredService<AdminPath>();
        await door.SetAsync("test-door-1", Ct);
        var chosen = await door.GetAsync(Ct);
        using var home = AdminPortClient(running);
        using var outside = AdminPortClient(running);
        outside.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.7");

        // Act
        using var fromHome = await home.GetAsync($"/{chosen}/", Ct);
        using var fromOutside = await outside.GetAsync($"/{chosen}/", Ct);

        // Assert
        fromHome.StatusCode.Should().Be(HttpStatusCode.OK);
        fromOutside.StatusCode.Should().Be(expectedFromOutside);
    }

    // Migrated and without an account: the server waits for its first-run setup, the one time /admin answers on the media port.
    private async Task<RunningHost> StartAsync(string appDir, params string[] extraArgs)
    {
        var host = TestHost.Create([$"--Stratos:AdminAppDir={appDir}", .. extraArgs]);
        _hosts.Add(host);
        var running = await host.StartAsync(cancellationToken: Ct);
        await StratosHost.MigrateAsync(running.App, Ct);
        return running;
    }

    private static HttpClient AdminPortClient(RunningHost running) =>
        new() { BaseAddress = new Uri($"http://127.0.0.1:{running.App.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value.HttpPort}") };

    private static async Task<HttpResponseMessage> GetAsync(RunningHost running, string path, string? acceptEncoding)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (acceptEncoding is not null)
        {
            foreach (var part in acceptEncoding.Split(',', StringSplitOptions.TrimEntries))
            {
                request.Headers.AcceptEncoding.Add(StringWithQualityHeaderValue.Parse(part));
            }
        }

        return await running.Client.SendAsync(request, Ct);
    }
}
