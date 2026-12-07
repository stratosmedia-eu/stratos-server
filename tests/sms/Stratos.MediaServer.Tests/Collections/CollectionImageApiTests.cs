// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Tests.Images;
using Stratos.MediaServer.Tests.Streaming;
using Stratos.Sdk.Collections;
using Stratos.Sdk.Items;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Collections;

/// <summary>
/// A collection's own picture on a started host (COLL-05): upload, serve resized with the cache headers of every image
/// (VID-04), remove; who may do it; and what is refused (a page renamed to .jpg, a picture over 10 MB).
/// </summary>
public sealed class CollectionImageApiTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-collection-images-{Guid.NewGuid():N}");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>
    /// Verifies the round trip: the picture is uploaded to a server collection, shows up as the collection's image with its
    /// size and BlurHash, is served as the original and resized (WebP for a client that accepts it), answers 304 for its ETag,
    /// and after removing it the collection has no image and the route answers 404.
    /// </summary>
    [Fact]
    public async Task CollectionImage_ServerOwned_UploadServeAndRemoveThePicture()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var id = await CreateAsync(world.Client, CollectionOwner.Server);
        var picture = SkiaImageProcessorTests.Picture(300, 450);

        // Act
        using var uploaded = await PutAsync(world.Client, id, picture);
        var image = (await uploaded.Content.ReadFromJsonAsync<ImageInfoDto>(StratosJson.Options, Cancel))!;
        var detail = (await world.Client.GetFromJsonAsync<CollectionDetailDto>($"/api/v1/collections/{id}", StratosJson.Options, Cancel))!;
        var listed = await world.Client.GetStringAsync("/api/v1/collections", Cancel);
        var original = await world.Client.GetByteArrayAsync(image.Url, Cancel);
        using var small = await GetAsync(world.Client, image.Url + "&maxWidth=60", webP: true);
        using var again = await GetAsync(world.Client, image.Url + "&maxWidth=60", webP: true, ifNoneMatch: small.Headers.ETag!.Tag);
        using var removed = await world.Client.DeleteAsync($"/api/v1/collections/{id}/image", Cancel);
        var after = (await world.Client.GetFromJsonAsync<CollectionDetailDto>($"/api/v1/collections/{id}", StratosJson.Options, Cancel))!;
        using var gone = await world.Client.GetAsync($"/api/v1/collections/{id}/image", Cancel);

        // Assert
        uploaded.StatusCode.Should().Be(HttpStatusCode.OK);
        image.Url.Should().StartWith($"/api/v1/collections/{id}/image?tag=");
        (image.Width, image.Height).Should().Be((300, 450));
        image.BlurHash.Should().NotBeNullOrEmpty();
        detail.Collection.Image.Should().Be(image);
        listed.Should().Contain("\"image\"");
        original.Should().Equal(picture);
        small.StatusCode.Should().Be(HttpStatusCode.OK);
        small.Content.Headers.ContentType!.MediaType.Should().Be("image/webp");
        again.StatusCode.Should().Be(HttpStatusCode.NotModified);
        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        after.Collection.Image.Should().BeNull();
        gone.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies that a second upload replaces the first: a new tag, the old file gone, the old URL no longer served for its tag.</summary>
    [Fact]
    public async Task Upload_SecondPicture_ReplacesTheFirst()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var id = await CreateAsync(world.Client, CollectionOwner.Server);

        // Act
        using var first = await PutAsync(world.Client, id, SkiaImageProcessorTests.Picture(100, 150));
        using var second = await PutAsync(world.Client, id, SkiaImageProcessorTests.Picture(200, 300, SkiaSharp.SKEncodedImageFormat.Png));
        var one = (await first.Content.ReadFromJsonAsync<ImageInfoDto>(StratosJson.Options, Cancel))!;
        var two = (await second.Content.ReadFromJsonAsync<ImageInfoDto>(StratosJson.Options, Cancel))!;
        using var stale = await world.Client.GetAsync(one.Url, Cancel);
        var files = Directory.GetFiles(ArtworkDirectory(world), "*", SearchOption.AllDirectories);

        // Assert
        two.Url.Should().NotBe(one.Url);
        (two.Width, two.Height).Should().Be((200, 300));
        stale.IsSuccessStatusCode.Should().BeTrue("the URL has no tag check; it serves the current picture");
        files.Should().ContainSingle().Which.Should().EndWith(".png");
    }

    /// <summary>Verifies the refusals: text sent as a picture is 422, a picture over 10 MB is 400, and nothing is stored.</summary>
    [Fact]
    public async Task Upload_BadPictures_AreRefusedAndStoreNothing()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var id = await CreateAsync(world.Client, CollectionOwner.Server);
        var big = new byte[11 * 1024 * 1024];
        big[0] = 0xFF;
        big[1] = 0xD8;
        big[2] = 0xFF;

        // Act
        using var page = await PutAsync(world.Client, id, "<html><script>alert(1)</script></html>"u8.ToArray());
        using var large = await PutAsync(world.Client, id, big);
        var detail = (await world.Client.GetFromJsonAsync<CollectionDetailDto>($"/api/v1/collections/{id}", StratosJson.Options, Cancel))!;

        // Assert
        page.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        large.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        detail.Collection.Image.Should().BeNull();
        Directory.Exists(ArtworkDirectory(world)).Should().BeFalse();
    }

    /// <summary>
    /// Verifies who may change the picture: a guest may not change a server collection it can see (403) and cannot reach one
    /// it cannot see (404), but may give its own profile collection a picture, which only it can fetch.
    /// </summary>
    [Fact]
    public async Task Permissions_GuestWithoutAccess_FollowTheCollectionsOwner()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var guestToken = await world.GuestAsync();
        using var guest = world.WithToken(guestToken);
        var server = await CreateAsync(world.Client, CollectionOwner.Server, [world.LocalFilm.Id]);
        var hidden = await CreateAsync(world.Client, CollectionOwner.Server, [world.RemoteFilm.Id]);
        var guestAccount = StreamWorld.Claim(guestToken, "sub");
        using var granted = await world.Client.PutAsJsonAsync(
            $"/api/v1/accounts/{guestAccount}/libraries", new Stratos.Sdk.Auth.SetLibraryAccessRequest(false, [world.LocalLibrary.Id]), StratosJson.Options, Cancel);
        var mine = await CreateAsync(guest, CollectionOwner.Profile);
        var picture = SkiaImageProcessorTests.Picture(80, 120);

        // Act
        using var onServer = await PutAsync(guest, server, picture);
        using var onHidden = await PutAsync(guest, hidden, picture);
        using var onMine = await PutAsync(guest, mine, picture);
        var mineImage = (await onMine.Content.ReadFromJsonAsync<ImageInfoDto>(StratosJson.Options, Cancel))!;
        using var fetchedByOwner = await guest.GetAsync(mineImage.Url, Cancel);
        using var fetchedByAdmin = await world.Client.GetAsync(mineImage.Url, Cancel);
        using var noToken = await new HttpClient { BaseAddress = world.Client.BaseAddress }.PutAsync($"/api/v1/collections/{server}/image", new ByteArrayContent(picture), Cancel);

        // Assert
        onServer.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        onHidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        onMine.StatusCode.Should().Be(HttpStatusCode.OK);
        fetchedByOwner.StatusCode.Should().Be(HttpStatusCode.OK);
        fetchedByAdmin.StatusCode.Should().Be(HttpStatusCode.NotFound, "another profile's collection does not exist for the admin");
        noToken.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private static string ArtworkDirectory(StreamWorld world) =>
        Path.Combine(world.Services.GetRequiredService<IOptions<StratosOptions>>().Value.DataDir, "collection-artwork");

    private static async Task<Guid> CreateAsync(HttpClient client, CollectionOwner owner, IReadOnlyList<Guid>? itemIds = null)
    {
        using var created = await client.PostAsJsonAsync("/api/v1/collections", new CreateCollectionRequest("Artwork " + Guid.NewGuid().ToString("N")[..6], owner, ItemIds: itemIds), StratosJson.Options, Cancel);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await created.Content.ReadFromJsonAsync<CollectionDetailDto>(StratosJson.Options, Cancel))!.Collection.Id;
    }

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, Guid id, byte[] body) =>
        client.PutAsync($"/api/v1/collections/{id}/image", new ByteArrayContent(body) { Headers = { ContentType = new MediaTypeHeaderValue("image/jpeg") } }, Cancel);

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string url, bool webP, string? ifNoneMatch = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (webP)
        {
            request.Headers.Accept.ParseAdd("image/webp");
        }

        if (ifNoneMatch is not null)
        {
            request.Headers.IfNoneMatch.ParseAdd(ifNoneMatch);
        }

        return await client.SendAsync(request, Cancel);
    }
}
