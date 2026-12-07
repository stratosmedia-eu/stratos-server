// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SkiaSharp;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Tests.Auth;
using Stratos.MediaServer.Tests.Streaming;
using Stratos.Sdk.Items;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>Scrub previews in the Jellyfin apps (TRK-03), through the compat port: the <c>Trickplay</c> info on the item, the playlist, and the JPEG tiles.</summary>
public sealed class CompatTrickplayTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-compat-trick-{Guid.NewGuid():N}");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies the widthless map, requested item fields, tile and playlist parity, and hidden and missing results.</summary>
    [Fact]
    public async Task Trickplay_ItemWithSprites_AnswersLikeJellyfin()
    {
        // Arrange
        await using var world = await CompatPlaybackTests.CompatWorld.StartAsync(_folder);
        Directory.CreateDirectory(Path.Combine(_folder, "Delta"));
        await File.WriteAllBytesAsync(Path.Combine(_folder, "Delta", "Delta.mkv"), [0, 0, 0, 0], Cancel);
        var item = await world.Streams.AddLocalItemAsync("Delta", "Delta/Delta.mkv");
        var cache = world.Streams.Services.GetRequiredService<IOptions<StratosOptions>>().Value.CacheDir;
        var sprites = Path.Combine(cache, "trickplay", item.Id.ToString("N"));
        Directory.CreateDirectory(sprites);
        for (var i = 0; i < 2; i++)
        {
            using var bitmap = new SKBitmap(64, 36);
            bitmap.Erase(SKColors.Orange);
            using var data = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Webp, 80);
            await File.WriteAllBytesAsync(Path.Combine(sprites, $"sheet-{i}.webp"), data.ToArray(), Cancel);
        }

        await File.WriteAllTextAsync(
            Path.Combine(sprites, "manifest.json"),
            JsonSerializer.Serialize(new { fingerprint = "f1", intervalMs = 10_000, thumbnailWidth = 32, thumbnailHeight = 18, columns = 2, rows = 2, thumbnailCount = 6, sheetCount = 2 }),
            Cancel);
        var token = await world.TokenAsync(AdminSignIn.Email, AdminSignIn.Password);
        var id = item.Id.ToString("N");
        var withoutSprites = world.Streams.LocalFilm.Id.ToString("N");
        await world.Streams.GuestAsync();
        var guest = await world.TokenAsync(StreamWorld.GuestEmail, StreamWorld.GuestPassword);

        // Act
        using var detail = await world.SendAsync(HttpMethod.Get, $"/Items/{id}", token);
        using var detailDocument = JsonDocument.Parse(await detail.Content.ReadAsStringAsync(Cancel));
        using var widthMap = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/Trickplay", token);
        using var emptyMap = await world.SendAsync(HttpMethod.Get, $"/Videos/{withoutSprites}/Trickplay", token);
        using var hiddenMap = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/Trickplay", guest);
        using var unknownMap = await world.SendAsync(HttpMethod.Get, $"/Videos/{Guid.CreateVersion7():N}/Trickplay", token);
        using var requested = await world.SendAsync(HttpMethod.Get, $"/Items?Ids={id},{withoutSprites}&Fields=Overview,TrIcKpLaY", token);
        using var defaultFields = await world.SendAsync(HttpMethod.Get, $"/Items?Ids={id}", token);
        using var hiddenItems = await world.SendAsync(HttpMethod.Get, $"/Items?Ids={id}&Fields=Trickplay", guest);
        var native = await world.Streams.Client.GetFromJsonAsync<TrickplayDto>($"/api/v1/items/{id}/trickplay", Cancel);
        using var playlist = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/Trickplay/32/tiles.m3u8?ApiKey={token}", null);
        using var playlistWithHeader = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/Trickplay/32/tiles.m3u8", token);
        using var tile = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/Trickplay/32/1.jpg", token);
        using var otherWidth = await world.SendAsync(HttpMethod.Get, $"/Videos/{id}/Trickplay/320/1.jpg", token);
        using var unknown = await world.SendAsync(HttpMethod.Get, $"/Videos/{Guid.NewGuid():N}/Trickplay/32/1.jpg", token);

        // Assert
        widthMap.StatusCode.Should().Be(HttpStatusCode.OK);
        emptyMap.StatusCode.Should().Be(HttpStatusCode.OK);
        hiddenMap.StatusCode.Should().Be(HttpStatusCode.NotFound);
        unknownMap.StatusCode.Should().Be(HttpStatusCode.NotFound);
        requested.StatusCode.Should().Be(HttpStatusCode.OK);
        defaultFields.StatusCode.Should().Be(HttpStatusCode.OK);
        hiddenItems.StatusCode.Should().Be(HttpStatusCode.OK);
        using var widthDocument = JsonDocument.Parse(await widthMap.Content.ReadAsStringAsync(Cancel));
        using var emptyDocument = JsonDocument.Parse(await emptyMap.Content.ReadAsStringAsync(Cancel));
        using var requestedDocument = JsonDocument.Parse(await requested.Content.ReadAsStringAsync(Cancel));
        using var defaultDocument = JsonDocument.Parse(await defaultFields.Content.ReadAsStringAsync(Cancel));
        using var hiddenDocument = JsonDocument.Parse(await hiddenItems.Content.ReadAsStringAsync(Cancel));
        var detailWidths = detailDocument.RootElement.GetProperty("Trickplay").GetProperty(id);
        JsonElement.DeepEquals(widthDocument.RootElement, detailWidths).Should().BeTrue();
        emptyDocument.RootElement.GetRawText().Should().Be("{}");
        var requestedItems = requestedDocument.RootElement.GetProperty("Items").EnumerateArray().ToArray();
        var requestedWidths = requestedItems.Single(entry => entry.GetProperty("Id").GetString() == id).GetProperty("Trickplay").GetProperty(id);
        JsonElement.DeepEquals(requestedWidths, detailWidths).Should().BeTrue();
        requestedItems.Single(entry => entry.GetProperty("Id").GetString() == withoutSprites).GetProperty("Trickplay").GetRawText().Should().Be("{}");
        defaultDocument.RootElement.GetProperty("Items")[0].TryGetProperty("Trickplay", out _).Should().BeFalse();
        hiddenDocument.RootElement.GetProperty("Items").GetArrayLength().Should().Be(0);
        native.Should().Be(new TrickplayDto(10_000, 32, 18, 2, 2, 6, 2, "f1"));
        var info = detailWidths.GetProperty("32");
        (info.GetProperty("Width").GetInt32(), info.GetProperty("Height").GetInt32(), info.GetProperty("TileWidth").GetInt32(), info.GetProperty("TileHeight").GetInt32())
            .Should().Be((32, 18, 2, 2));
        (info.GetProperty("ThumbnailCount").GetInt32(), info.GetProperty("Interval").GetInt32()).Should().Be((6, 10_000));
        var text = await playlist.Content.ReadAsStringAsync(Cancel);
        text.Should().StartWith("#EXTM3U").And.Contain("#EXT-X-IMAGES-ONLY").And.Contain("#EXT-X-TILES:RESOLUTION=32x18,LAYOUT=2x2,DURATION=10");
        text.Should().Contain("#EXTINF:40,").And.Contain("#EXTINF:20,", "the last tile holds the two thumbnails that are left");
        text.Should().Contain($"1.jpg?MediaSourceId={id}&ApiKey=");
        (await playlistWithHeader.Content.ReadAsStringAsync(Cancel)).Should().NotContain("ApiKey");
        tile.StatusCode.Should().Be(HttpStatusCode.OK);
        tile.Content.Headers.ContentType!.MediaType.Should().Be("image/jpeg");
        using var tileBitmap = SKBitmap.Decode(await tile.Content.ReadAsByteArrayAsync(Cancel));
        tileBitmap.Should().NotBeNull();
        tileBitmap?.Width.Should().Be(info.GetProperty("Width").GetInt32() * info.GetProperty("TileWidth").GetInt32());
        tileBitmap?.Height.Should().Be(info.GetProperty("Height").GetInt32() * info.GetProperty("TileHeight").GetInt32());
        otherWidth.StatusCode.Should().Be(HttpStatusCode.NotFound);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
