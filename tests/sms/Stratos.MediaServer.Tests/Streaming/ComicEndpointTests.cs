// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.Core.Items;
using Stratos.MediaServer.Configuration;
using Stratos.Plugin.Comics.Data;
using Stratos.Plugin.Comics.Model;
using Stratos.Sdk;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Streaming;

/// <summary>Exercises the comic page, manifest, and page-progress endpoints and their profile visibility filter.</summary>
public sealed class ComicEndpointTests : IDisposable
{
    /// <summary>A tiny PNG (1×1, transparent) used as every page of the test comic.</summary>
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=");

    private sealed record ProgressDto(int Page, int PageCount, DateTimeOffset UpdatedAt);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-comic-endpoints-{Guid.NewGuid():N}");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies a page renders as WebP, out-of-range pages are 404, and a hidden profile cannot read the issue.</summary>
    [Fact]
    public async Task Pages_VisibleIssue_RendersPagesAndHidesFromOtherProfiles()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var issue = await AddIssueAsync(world, "Romance Dawn");

        // Act
        using var page = await world.Client.GetAsync($"/api/v1/items/{issue.Id}/pages/1?width=500", Cancel);
        using var outOfRange = await world.Client.GetAsync($"/api/v1/items/{issue.Id}/pages/3", Cancel);
        using var guest = world.WithToken(await world.GuestAsync());
        using var hidden = await guest.GetAsync($"/api/v1/items/{issue.Id}/pages/1", Cancel);
        using var hiddenManifest = await guest.GetAsync($"/api/v1/items/{issue.Id}/pages", Cancel);

        // Assert
        page.StatusCode.Should().Be(HttpStatusCode.OK, await page.Content.ReadAsStringAsync(Cancel));
        page.Content.Headers.ContentType!.MediaType.Should().Be("image/webp");
        page.Headers.CacheControl!.ToString().Should().Contain("max-age=86400");
        outOfRange.StatusCode.Should().Be(HttpStatusCode.NotFound);
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        hiddenManifest.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies the manifest lists the stored pages in reading order.</summary>
    [Fact]
    public async Task Manifest_VisibleIssue_ListsEveryPage()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var issue = await AddIssueAsync(world, "Romance Dawn");

        // Act
        using var manifest = await world.Client.GetAsync($"/api/v1/items/{issue.Id}/pages", Cancel);
        var body = await manifest.Content.ReadFromJsonAsync<JsonElement>(StratosJson.Options, Cancel);

        // Assert
        manifest.StatusCode.Should().Be(HttpStatusCode.OK);
        body.GetProperty("pageCount").GetInt32().Should().Be(2);
        body.GetProperty("pages").GetArrayLength().Should().Be(2);
    }

    /// <summary>Verifies widths are rounded to fixed buckets, so requests for many sizes fill at most one cached file per bucket.</summary>
    [Fact]
    public async Task Pages_WidthsInOneBucket_ShareOneCachedFile()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var issue = await AddIssueAsync(world, "Romance Dawn");
        var cacheRoot = Path.Combine(world.Services.GetRequiredService<IOptions<StratosOptions>>().Value.CacheDir, "images", "resized", issue.Id.ToString("N"));

        // Act
        foreach (var width in new[] { 500, 501, 720, 333 })
        {
            using var response = await world.Client.GetAsync($"/api/v1/items/{issue.Id}/pages/1?width={width}", Cancel);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        // Assert: 500, 501 and 720 round up to the 720 bucket, 333 to 480, so two cached files
        Directory.GetFiles(cacheRoot, "comic-*.webp").Should().HaveCount(2);
    }

    /// <summary>Verifies a profile's page progress is saved and read back, and a hidden profile cannot save it.</summary>
    [Fact]
    public async Task ReadingProgress_VisibleIssue_SavesAndReadsBack()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var issue = await AddIssueAsync(world, "Romance Dawn");
        using var body = new StringContent("{\"page\":2,\"pageCount\":2}", Encoding.UTF8, "application/json");
        using var guest = world.WithToken(await world.GuestAsync());
        using var guestBody = new StringContent("{\"page\":1,\"pageCount\":2}", Encoding.UTF8, "application/json");

        // Act
        using var saved = await world.Client.PutAsync($"/api/v1/items/{issue.Id}/comic-progress", body, Cancel);
        using var read = await world.Client.GetAsync($"/api/v1/items/{issue.Id}/comic-progress", Cancel);
        using var hiddenSave = await guest.PutAsync($"/api/v1/items/{issue.Id}/comic-progress", guestBody, Cancel);
        var progress = await read.Content.ReadFromJsonAsync<ProgressDto>(StratosJson.Options, Cancel);

        // Assert
        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Cancel));
        read.StatusCode.Should().Be(HttpStatusCode.OK);
        progress!.Page.Should().Be(2);
        progress.PageCount.Should().Be(2);
        hiddenSave.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Creates a two-page CBZ on the local library root and the issue's stored details.</summary>
    private async Task<MediaItem> AddIssueAsync(StreamWorld world, string title)
    {
        Directory.CreateDirectory(_folder);
        var path = $"{title}.cbz";
        using (var zip = ZipFile.Open(Path.Combine(_folder, path), ZipArchiveMode.Create))
        {
            foreach (var entry in new[] { "001.png", "002.png" })
            {
                using var stream = zip.CreateEntry(entry).Open();
                await stream.WriteAsync(Png, Cancel);
            }
        }

        var item = MediaItem.Create(Guid.CreateVersion7(), world.LocalLibrary.Id, ItemKind.ComicIssue, title, world.Clock.GetUtcNow(),
            rootId: world.LocalLibrary.Roots[0].Id, path: path).Value;
        (await world.Services.GetRequiredService<IMediaItemRepository>().AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        await world.Services.GetRequiredService<IComicStore>().SaveIssueAsync(new ComicDetails(item.Id, world.LocalLibrary.Id, ComicFormat.Cbz)
        {
            Pages = [new ComicPage("001.png", Png.Length), new ComicPage("002.png", Png.Length)],
        }, Cancel);
        return item;
    }
}
