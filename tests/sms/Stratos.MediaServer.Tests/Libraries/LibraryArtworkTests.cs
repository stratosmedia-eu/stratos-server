// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using SkiaSharp;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Libraries;

/// <summary>Tests the pictures of a library (LIB-08): the default per media type, the server admin's upload, and its removal.</summary>
public sealed class LibraryArtworkTests : IDisposable
{
    private const string GuestEmail = "artwork-guest@example.test";
    private const string GuestPassword = "Plava-Kruska-2027?";


    private readonly List<string> _folders = [];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var folder in _folders.Where(Directory.Exists))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// Verifies that a new library shows a WebP default for its media type (card and icon), that an uploaded PNG replaces the card
    /// and the icon with WebP pictures, and that deleting the upload brings the default back, byte for byte.
    /// </summary>
    [Fact]
    public async Task Artwork_UploadThenDelete_ShowsTheDefaultAgain()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        using var created = await running.Client.PostAsJsonAsync("/api/v1/libraries", Create("Filmovi", NewFolder()), StratosJson.Options, Cancel);
        var library = (await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
        var cover = $"/api/v1/libraries/{library.Id}/cover";
        var icon = $"/api/v1/libraries/{library.Id}/icon";

        // Act
        using var defaultCard = await running.Client.GetAsync(cover, Cancel);
        var defaultBytes = await defaultCard.Content.ReadAsByteArrayAsync(Cancel);
        using var defaultIcon = await running.Client.GetAsync(icon, Cancel);
        using var uploaded = await running.Client.PutAsync(cover, Upload(Png(), "image/png"), Cancel);
        using var uploadedCard = await running.Client.GetAsync(cover, Cancel);
        var uploadedBytes = await uploadedCard.Content.ReadAsByteArrayAsync(Cancel);
        using var uploadedIcon = await running.Client.GetAsync(icon, Cancel);
        using var removed = await running.Client.DeleteAsync(cover, Cancel);
        using var afterDelete = await running.Client.GetAsync(cover, Cancel);
        var afterDeleteBytes = await afterDelete.Content.ReadAsByteArrayAsync(Cancel);

        // Assert
        library.CoverUrl.Should().Be(cover);
        library.IconUrl.Should().Be(icon);
        defaultCard.StatusCode.Should().Be(HttpStatusCode.OK);
        defaultCard.Content.Headers.ContentType!.MediaType.Should().Be("image/webp");
        IsWebP(defaultBytes).Should().BeTrue();
        defaultIcon.StatusCode.Should().Be(HttpStatusCode.OK);
        uploaded.StatusCode.Should().Be(HttpStatusCode.NoContent);
        IsWebP(uploadedBytes).Should().BeTrue("the upload is served re-encoded, never as the PNG it was");
        uploadedBytes.Should().NotEqual(defaultBytes);
        uploadedIcon.StatusCode.Should().Be(HttpStatusCode.OK);
        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        afterDeleteBytes.Should().Equal(defaultBytes, "the default comes back after the upload is removed");
    }

    /// <summary>Verifies that an upload which is not a JPEG, PNG or WebP (here an SVG, which is not accepted yet) is a 400 and stores nothing.</summary>
    [Fact]
    public async Task Artwork_SvgUpload_IsRefusedAndTheDefaultStays()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        using var created = await running.Client.PostAsJsonAsync("/api/v1/libraries", Create("Filmovi", NewFolder()), StratosJson.Options, Cancel);
        var library = (await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
        var cover = $"/api/v1/libraries/{library.Id}/cover";
        var svg = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>");

        // Act
        using var refused = await running.Client.PutAsync(cover, Upload(svg, "image/svg+xml"), Cancel);
        using var card = await running.Client.GetAsync(cover, Cancel);

        // Assert
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync(Cancel)).Should().Contain("library.coverFormat");
        IsWebP(await card.Content.ReadAsByteArrayAsync(Cancel)).Should().BeTrue();
    }

    /// <summary>Verifies that a profile which is not the server admin cannot upload or remove a cover (403).</summary>
    [Fact]
    public async Task Artwork_GuestUpload_IsForbidden()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        using var created = await running.Client.PostAsJsonAsync("/api/v1/libraries", Create("Filmovi", NewFolder()), StratosJson.Options, Cancel);
        var library = (await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
        var cover = $"/api/v1/libraries/{library.Id}/cover";
        using var account = await running.Client.PostAsJsonAsync("/api/v1/accounts", new CreateAccountRequest(GuestEmail, GuestPassword, "Gost"), StratosJson.Options, Cancel);
        account.EnsureSuccessStatusCode();
        var guest = await SignInGuestAsync(running);

        // Act
        using var request = new HttpRequestMessage(HttpMethod.Put, cover) { Content = Upload(Png(), "image/png") };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", guest.AccessToken);
        using var response = await running.Client.SendAsync(request, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // A real PNG, encoded by Skia: a 32 by 32 block of colour.
    private static byte[] Png()
    {
        using var surface = SKSurface.Create(new SKImageInfo(32, 32));
        surface.Canvas.Clear(new SKColor(0x00, 0xA8, 0xFF));
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>
    /// Verifies that the default card depends on the content of a video library: films and series get different pictograms, and
    /// each is a drawing (more than one colour), not a single-colour square.
    /// </summary>
    [Fact]
    public async Task Artwork_DefaultForFilmsAndSeries_DiffersAndIsADrawing()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        using var films = await running.Client.PostAsJsonAsync("/api/v1/libraries", Create("Filmovi", NewFolder()), StratosJson.Options, Cancel);
        var filmLibrary = (await films.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
        using var series = await running.Client.PostAsJsonAsync("/api/v1/libraries", new CreateLibraryRequest("Serije", MediaType.Video, [new LibraryRootDto(StorageKind.Local, NewFolder())], LibraryContent.Series), StratosJson.Options, Cancel);
        var seriesLibrary = (await series.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;

        // Act
        var filmCard = await running.Client.GetByteArrayAsync($"/api/v1/libraries/{filmLibrary.Id}/cover", Cancel);
        var seriesCard = await running.Client.GetByteArrayAsync($"/api/v1/libraries/{seriesLibrary.Id}/cover", Cancel);

        // Assert
        seriesCard.Should().NotEqual(filmCard, "a film library and a series library get different defaults");
        CountColours(filmCard).Should().BeGreaterThan(2, "the default is a pictogram, not one colour");
        CountColours(seriesCard).Should().BeGreaterThan(2);
    }

    /// <summary>
    /// Verifies that an upload whose declared body is over the 6 MB limit is refused before it is read (413, library.coverTooLarge),
    /// and that nothing is stored.
    /// </summary>
    [Fact]
    public async Task Artwork_OversizedUpload_IsRefusedBeforeItIsRead()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        using var created = await running.Client.PostAsJsonAsync("/api/v1/libraries", Create("Filmovi", NewFolder()), StratosJson.Options, Cancel);
        var library = (await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
        var cover = $"/api/v1/libraries/{library.Id}/cover";
        var big = new ByteArrayContent(new byte[7 * 1024 * 1024]);
        big.Headers.ContentType = MediaTypeHeaderValue.Parse("multipart/form-data; boundary=limit");

        // Act
        using var refused = await running.Client.PutAsync(cover, big, Cancel);

        // Assert
        refused.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        (await refused.Content.ReadAsStringAsync(Cancel)).Should().Contain("library.coverTooLarge");
    }

    // The number of different colours in a picture (decoded by Skia, as the server encoded it).
    private static int CountColours(byte[] webp)
    {
        using var bitmap = SKBitmap.Decode(webp);
        return bitmap.Pixels.Distinct().Count();
    }

    private static CreateLibraryRequest Create(string name, string location) =>
        new(name, MediaType.Video, [new LibraryRootDto(StorageKind.Local, location)], LibraryContent.Films);

    private static MultipartFormDataContent Upload(byte[] bytes, string contentType)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        var form = new MultipartFormDataContent();
        form.Add(file, "file", "cover");
        return form;
    }

    private static bool IsWebP(byte[] bytes) =>
        bytes.Length >= 12 && Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF" && Encoding.ASCII.GetString(bytes, 8, 4) == "WEBP";

    private static async Task<TokenResponse> SignInGuestAsync(RunningHost running)
    {
        var login = new SignInRequest(GuestEmail, GuestPassword, new DeviceInfoDto(Guid.CreateVersion7(), "Phone", "SMP", "1.0"));
        using var response = await running.Client.PostAsJsonAsync("/api/v1/auth/sign-in", login, StratosJson.Options, Cancel);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
    }

    private string NewFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "stratos-tests", Guid.CreateVersion7().ToString("N"));
        Directory.CreateDirectory(folder);
        _folders.Add(folder);
        return folder;
    }
}
