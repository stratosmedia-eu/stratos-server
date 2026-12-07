// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Items;
using Stratos.Plugin.Ebooks.Data;
using Stratos.Plugin.Ebooks.Model;
using Stratos.Sdk;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Streaming;

/// <summary>Exercises ebook position endpoints and their profile visibility filter.</summary>
public sealed class EbookEndpointTests : IDisposable
{
    private sealed record PositionDto(string? Cfi = null, decimal? Percentage = null, DateTimeOffset UpdatedAt = default);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-ebook-endpoints-{Guid.NewGuid():N}");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies EPUB CFI and PDF percentage positions round-trip and hidden profiles cannot read them.</summary>
    [Fact]
    public async Task ReadingProgress_EpubAndPdfPositions_AreStoredAndProfileScoped()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var epub = await AddBookAsync(world, "Novel", BookFormat.Epub);
        var pdf = await AddBookAsync(world, "Scan", BookFormat.Pdf);
        const string cfi = "epubcfi(/6/4[chapter]!/4/2/2:10)";

        // Act
        using var epubBody = new StringContent($"{{\"cfi\":\"{cfi}\",\"percentage\":12.5}}", Encoding.UTF8, "application/json");
        using var savedEpub = await world.Client.PutAsync($"/api/v1/items/{epub.Id}/ebook-progress", epubBody, Cancel);
        using var readEpub = await world.Client.GetAsync($"/api/v1/items/{epub.Id}/ebook-progress", Cancel);
        using var pdfBody = new StringContent("{\"percentage\":42.5}", Encoding.UTF8, "application/json");
        using var savedPdf = await world.Client.PutAsync($"/api/v1/items/{pdf.Id}/ebook-progress", pdfBody, Cancel);
        using var invalidPdfBody = new StringContent("{\"percentage\":100.01}", Encoding.UTF8, "application/json");
        using var invalidPdf = await world.Client.PutAsync($"/api/v1/items/{pdf.Id}/ebook-progress", invalidPdfBody, Cancel);
        using var guest = world.WithToken(await world.GuestAsync());
        using var hiddenEpub = await guest.GetAsync($"/api/v1/items/{epub.Id}/ebook-progress", Cancel);
        using var continues = await world.Client.GetAsync("/api/v1/accounts/me/ebooks/continue", Cancel);
        var epubPosition = await readEpub.Content.ReadFromJsonAsync<PositionDto>(StratosJson.Options, Cancel);
        var pdfPosition = await savedPdf.Content.ReadFromJsonAsync<PositionDto>(StratosJson.Options, Cancel);
        var continueItems = await continues.Content.ReadFromJsonAsync<JsonElement>(StratosJson.Options, Cancel);

        // Assert
        savedEpub.StatusCode.Should().Be(HttpStatusCode.OK, await savedEpub.Content.ReadAsStringAsync(Cancel));
        readEpub.StatusCode.Should().Be(HttpStatusCode.OK);
        epubPosition!.Cfi.Should().Be(cfi);
        epubPosition.Percentage.Should().Be(12.5m);
        savedPdf.StatusCode.Should().Be(HttpStatusCode.OK, await savedPdf.Content.ReadAsStringAsync(Cancel));
        pdfPosition!.Percentage.Should().Be(42.5m);
        pdfPosition.Cfi.Should().BeNull();
        invalidPdf.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        hiddenEpub.StatusCode.Should().Be(HttpStatusCode.NotFound);
        continueItems.GetArrayLength().Should().Be(2);
    }

    /// <summary>Verifies an EPUB saved at 100 percent, with its CFI, leaves the profile's Continue reading list.</summary>
    [Fact]
    public async Task ContinueReading_FinishedEpub_IsRemoved()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var epub = await AddBookAsync(world, "Novel", BookFormat.Epub);
        using var reading = new StringContent("{\"cfi\":\"epubcfi(/6/4[chapter]!/4/2/2:10)\",\"percentage\":40}", Encoding.UTF8, "application/json");
        using var finished = new StringContent("{\"cfi\":\"epubcfi(/6/4[chapter]!/4/2/2:10)\",\"percentage\":100}", Encoding.UTF8, "application/json");

        // Act
        using var startedSaved = await world.Client.PutAsync($"/api/v1/items/{epub.Id}/ebook-progress", reading, Cancel);
        using var before = await world.Client.GetAsync("/api/v1/accounts/me/ebooks/continue", Cancel);
        using var finishedSaved = await world.Client.PutAsync($"/api/v1/items/{epub.Id}/ebook-progress", finished, Cancel);
        using var after = await world.Client.GetAsync("/api/v1/accounts/me/ebooks/continue", Cancel);
        var listedBefore = await before.Content.ReadFromJsonAsync<JsonElement>(StratosJson.Options, Cancel);
        var listedAfter = await after.Content.ReadFromJsonAsync<JsonElement>(StratosJson.Options, Cancel);

        // Assert
        startedSaved.StatusCode.Should().Be(HttpStatusCode.OK, await startedSaved.Content.ReadAsStringAsync(Cancel));
        finishedSaved.StatusCode.Should().Be(HttpStatusCode.OK, await finishedSaved.Content.ReadAsStringAsync(Cancel));
        listedBefore.GetArrayLength().Should().Be(1);
        listedAfter.GetArrayLength().Should().Be(0);
    }

    /// <summary>Verifies a PDF saved at 100 percent leaves the profile's Continue reading list.</summary>
    [Fact]
    public async Task ContinueReading_FinishedPdf_IsRemoved()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var pdf = await AddBookAsync(world, "Document", BookFormat.Pdf);
        using var reading = new StringContent("{\"percentage\":50.0}", Encoding.UTF8, "application/json");
        using var finished = new StringContent("{\"percentage\":100.0}", Encoding.UTF8, "application/json");

        // Act
        using var startedSaved = await world.Client.PutAsync($"/api/v1/items/{pdf.Id}/ebook-progress", reading, Cancel);
        using var before = await world.Client.GetAsync("/api/v1/accounts/me/ebooks/continue", Cancel);
        using var finishedSaved = await world.Client.PutAsync($"/api/v1/items/{pdf.Id}/ebook-progress", finished, Cancel);
        using var after = await world.Client.GetAsync("/api/v1/accounts/me/ebooks/continue", Cancel);
        var listedBefore = await before.Content.ReadFromJsonAsync<JsonElement>(StratosJson.Options, Cancel);
        var listedAfter = await after.Content.ReadFromJsonAsync<JsonElement>(StratosJson.Options, Cancel);

        // Assert
        startedSaved.StatusCode.Should().Be(HttpStatusCode.OK, await startedSaved.Content.ReadAsStringAsync(Cancel));
        finishedSaved.StatusCode.Should().Be(HttpStatusCode.OK, await finishedSaved.Content.ReadAsStringAsync(Cancel));
        listedBefore.GetArrayLength().Should().Be(1);
        listedAfter.GetArrayLength().Should().Be(0);
    }

    /// <summary>Verifies that PDF progress cannot include a CFI and EPUB progress requires a valid CFI.</summary>
    [Fact]
    public async Task ReadingProgress_FormatValidation_EnforcesCorrectFields()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var pdf = await AddBookAsync(world, "PdfDoc", BookFormat.Pdf);
        var epub = await AddBookAsync(world, "EpubDoc", BookFormat.Epub);

        // Act: PDF with CFI is rejected
        using var pdfWithCfi = new StringContent("{\"cfi\":\"epubcfi(/6/2)\",\"percentage\":30}", Encoding.UTF8, "application/json");
        using var pdfWithCfiRes = await world.Client.PutAsync($"/api/v1/items/{pdf.Id}/ebook-progress", pdfWithCfi, Cancel);

        // Act: EPUB without CFI is rejected
        using var epubNoCfi = new StringContent("{\"percentage\":30}", Encoding.UTF8, "application/json");
        using var epubNoCfiRes = await world.Client.PutAsync($"/api/v1/items/{epub.Id}/ebook-progress", epubNoCfi, Cancel);

        // Act: EPUB with invalid CFI is rejected
        using var epubBadCfi = new StringContent("{\"cfi\":\"not-a-cfi\",\"percentage\":30}", Encoding.UTF8, "application/json");
        using var epubBadCfiRes = await world.Client.PutAsync($"/api/v1/items/{epub.Id}/ebook-progress", epubBadCfi, Cancel);

        // Assert
        pdfWithCfiRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        epubNoCfiRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        epubBadCfiRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>Verifies that percentage out of range or with excessive decimal places is rejected.</summary>
    [Theory]
    [InlineData(-0.01)]
    [InlineData(100.01)]
    [InlineData(50.123)]
    public async Task ReadingProgress_InvalidPercentage_ReturnsBadRequest(decimal percentage)
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var pdf = await AddBookAsync(world, "Doc", BookFormat.Pdf);
        using var body = new StringContent($"{{\"percentage\":{percentage}}}", Encoding.UTF8, "application/json");

        // Act
        using var response = await world.Client.PutAsync($"/api/v1/items/{pdf.Id}/ebook-progress", body, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private static async Task<MediaItem> AddBookAsync(StreamWorld world, string title, BookFormat format)
    {
        var item = MediaItem.Create(Guid.CreateVersion7(), world.LocalLibrary.Id, ItemKind.Book, title, world.Clock.GetUtcNow()).Value;
        (await world.Services.GetRequiredService<IMediaItemRepository>().AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        await world.Services.GetRequiredService<IEbookStore>().SaveBookAsync(new EbookDetails(item.Id, world.LocalLibrary.Id, format), Cancel);
        return item;
    }
}
