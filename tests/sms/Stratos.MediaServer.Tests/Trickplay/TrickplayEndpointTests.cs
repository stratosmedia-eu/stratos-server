// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Items;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Plugins;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Trickplay;

/// <summary><c>/api/v1/items/{id}/trickplay</c> (TRK-03) in the real host: the layout, the WebP and JPEG sheets, caching, and the access policy.</summary>
public sealed class TrickplayEndpointTests : IDisposable
{
    private const string Fingerprint = "abcdef0123456789abcdef01";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private readonly string _media = Path.Combine(Path.GetTempPath(), $"stratos-trickplay-media-{Guid.NewGuid():N}");
    private readonly string _cache = Path.Combine(Path.GetTempPath(), $"stratos-trickplay-cache-{Guid.NewGuid():N}");

    /// <summary>Creates the folders: one film, and an empty cache.</summary>
    public TrickplayEndpointTests()
    {
        Directory.CreateDirectory(_media);
        File.WriteAllText(Path.Combine(_media, "Arrival (2016).mkv"), "not really a video");
        Directory.CreateDirectory(_cache);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var folder in new[] { _media, _cache }.Where(Directory.Exists))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Verifies the layout, both sheet formats, the long cache headers with the tag, the 304, and the 404s for a bad index and an item without sprites.</summary>
    [Fact]
    public async Task Trickplay_ItemWithSprites_ServesLayoutAndSheets()
    {
        // Arrange
        using var host = TestHost.Create([new VideoPlugin()], $"--Stratos:CacheDir={_cache}");
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var item = await ScanAsync(running);
        WriteSprites(item);

        // Act
        var layout = await running.Client.GetFromJsonAsync<TrickplayDto>($"/api/v1/items/{item}/trickplay", StratosJson.Options, Cancel);
        using var webp = await running.Client.GetAsync($"/api/v1/items/{item}/trickplay/0.webp?tag={Fingerprint}", Cancel);
        using var jpeg = await running.Client.GetAsync($"/api/v1/items/{item}/trickplay/1.jpg?tag={Fingerprint}", Cancel);
        using var untagged = await running.Client.GetAsync($"/api/v1/items/{item}/trickplay/0.webp", Cancel);
        using var conditional = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/items/{item}/trickplay/0.webp");
        conditional.Headers.IfNoneMatch.Add(webp.Headers.ETag!);
        using var notModified = await running.Client.SendAsync(conditional, Cancel);
        using var badIndex = await running.Client.GetAsync($"/api/v1/items/{item}/trickplay/2.jpg", Cancel);
        using var noSprites = await running.Client.GetAsync($"/api/v1/items/{Guid.CreateVersion7()}/trickplay", Cancel);

        // Assert
        layout.Should().Be(new TrickplayDto(10_000L, 32, 18, 2, 2, 6, 2, Fingerprint));
        webp.StatusCode.Should().Be(HttpStatusCode.OK);
        webp.Content.Headers.ContentType!.MediaType.Should().Be("image/webp");
        webp.Headers.CacheControl!.ToString().Should().Contain("immutable");
        jpeg.StatusCode.Should().Be(HttpStatusCode.OK);
        jpeg.Content.Headers.ContentType!.MediaType.Should().Be("image/jpeg");
        (await jpeg.Content.ReadAsByteArrayAsync(Cancel)).Take(2).Should().Equal(0xFF, 0xD8);
        untagged.Headers.CacheControl!.ToString().Should().Contain("must-revalidate");
        notModified.StatusCode.Should().Be(HttpStatusCode.NotModified);
        badIndex.StatusCode.Should().Be(HttpStatusCode.NotFound);
        noSprites.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies that a profile that may not see the item gets the same 404 as for an item without sprites, and an anonymous request a 401.</summary>
    [Fact]
    public async Task Trickplay_ProfileWithoutAccess_IsNotFound()
    {
        // Arrange
        using var host = TestHost.Create([new VideoPlugin()], $"--Stratos:CacheDir={_cache}");
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var item = await ScanAsync(running);
        WriteSprites(item);
        const string email = "guest@example.test";
        const string password = "Plava-Kruska-2027?";
        (await running.Client.PostAsJsonAsync("/api/v1/accounts", new CreateAccountRequest(email, password, "Gost"), StratosJson.Options, Cancel)).EnsureSuccessStatusCode();
        var login = new SignInRequest(email, password, new DeviceInfoDto(Guid.CreateVersion7(), "Phone", "SMP", "1.0"));
        using var signedIn = await running.NewClient().PostAsJsonAsync("/api/v1/auth/sign-in", login, StratosJson.Options, Cancel);
        var guest = (await signedIn.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;

        // Act
        using var layout = await SendAsync(running, guest, $"/api/v1/items/{item}/trickplay");
        using var sheet = await SendAsync(running, guest, $"/api/v1/items/{item}/trickplay/0.jpg");
        using var anonymous = await SendAsync(running, null, $"/api/v1/items/{item}/trickplay");

        // Assert
        layout.StatusCode.Should().Be(HttpStatusCode.NotFound);
        sheet.StatusCode.Should().Be(HttpStatusCode.NotFound);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private static async Task<HttpResponseMessage> SendAsync(RunningHost running, TokenResponse? token, string url)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token.AccessToken);
        using var client = running.NewClient();
        return await client.SendAsync(request, Cancel);
    }

    private void WriteSprites(Guid item)
    {
        var folder = Path.Combine(_cache, "trickplay", item.ToString("N"));
        Directory.CreateDirectory(folder);
        for (var i = 0; i < 2; i++)
        {
            using var bitmap = new SKBitmap(64, 36);
            bitmap.Erase(SKColors.CornflowerBlue);
            using var data = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Webp, 80);
            File.WriteAllBytes(Path.Combine(folder, $"sheet-{i}.webp"), data.ToArray());
        }

        File.WriteAllText(
            Path.Combine(folder, "manifest.json"),
            JsonSerializer.Serialize(new { fingerprint = Fingerprint, intervalMs = 10_000, thumbnailWidth = 32, thumbnailHeight = 18, columns = 2, rows = 2, thumbnailCount = 6, sheetCount = 2 }));
    }

    private async Task<Guid> ScanAsync(RunningHost running)
    {
        using var created = await running.Client.PostAsJsonAsync(
            "/api/v1/libraries",
            new CreateLibraryRequest("Filmovi", MediaType.Video, [new LibraryRootDto(StorageKind.Local, _media)], Stratos.Sdk.Libraries.LibraryContent.Films),
            StratosJson.Options,
            Cancel);
        var library = (await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
        (await running.Client.PostAsync($"/api/v1/libraries/{library.Id}/scan", null, Cancel)).EnsureSuccessStatusCode();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(Timeout);
        while (true)
        {
            var page = (await running.Client.GetFromJsonAsync<PagedResult<MediaItemSummaryDto>>($"/api/v1/libraries/{library.Id}/items", StratosJson.Options, timeout.Token))!;
            if (page.Items.Count > 0)
            {
                return page.Items[0].Id;
            }

            await Task.Delay(25, timeout.Token);
        }
    }

    /// <summary>A Video domain provider that takes every <c>.mkv</c> file as a movie.</summary>
    private sealed class VideoPlugin : IStratosPlugin
    {
        public PluginDescriptor Descriptor { get; } = new("trickplay_endpoint_test", "Trickplay endpoint test", "1.0.0", PluginKind.DomainProvider, MediaType.Video);

        public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        {
            services.AddSingleton<IMediaScanner, Scanner>();
            services.AddSingleton<IItemResolver, Resolver>();
        }

        private sealed class Scanner : IMediaScanner
        {
            public MediaType MediaType => MediaType.Video;

            public ValueTask<ScanDecision> InspectAsync(ScanEntry entry, CancellationToken cancellationToken = default) =>
                ValueTask.FromResult(entry.IsDirectory ? ScanDecision.Descend : entry.Name.EndsWith(".mkv", StringComparison.Ordinal) ? ScanDecision.Resolve : ScanDecision.Skip);
        }

        private sealed class Resolver : IItemResolver
        {
            public MediaType MediaType => MediaType.Video;

            public ValueTask<ItemResolution?> ResolveAsync(ScanEntry entry, CancellationToken cancellationToken = default) =>
                ValueTask.FromResult<ItemResolution?>(new ItemResolution(new ItemIdentity(ItemKind.Movie, Path.GetFileNameWithoutExtension(entry.Name))));
        }
    }
}
