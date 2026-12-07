// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Items;
using Stratos.Core.Subtitles;
using Stratos.MediaServer.Tests.Streaming;

namespace Stratos.MediaServer.Tests.Subtitles;

/// <summary>Tests <c>GET /api/v1/items/{id}/subtitles/{index}.{ext}</c> (SUB-03.1): formats, tokens, and the access policy.</summary>
public sealed class SubtitleEndpointTests : IDisposable
{
    private const string Croatian = "Dobro jutro, čovječe!";

    private static readonly DateTimeOffset _modified = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Directory.CreateTempSubdirectory("stratos-subtitle-endpoint-").FullName;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>Verifies the json form: cues in milliseconds with camelCase names, as application/json.</summary>
    [Fact]
    public async Task Get_Json_DeliversCuesInMilliseconds()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var item = await AddItemWithSidecarAsync(world, "Gamma.hr.srt", "subrip", "hrv", Encoding.UTF8.GetBytes($"1\n00:00:01,000 --> 00:00:02,500\n{Croatian}\nline two\n"));
        var token = await world.IssueAsync(item.Id);
        using var anonymous = world.Anonymous();

        // Act
        using var response = await anonymous.GetAsync($"/api/v1/items/{item.Id}/subtitles/0.json?token={token}", Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        using var document = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel));
        var cue = document.RootElement.GetProperty("cues").EnumerateArray().Single();
        cue.GetProperty("startMs").GetInt64().Should().Be(1000);
        cue.GetProperty("endMs").GetInt64().Should().Be(2500);
        cue.GetProperty("text").GetString().Should().Be($"{Croatian}\nline two");
    }

    /// <summary>Verifies delivery with a stream token: WebVTT and SubRip with their media types and the right text, and a no-cache header.</summary>
    [Fact]
    public async Task Get_StreamToken_DeliversTheTrackInTheAskedFormat()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var item = await AddItemWithSidecarAsync(world, "Gamma.hr.srt", "subrip", "hrv", Encoding.UTF8.GetBytes($"1\n00:00:01,000 --> 00:00:02,000\n{Croatian}\n"));
        var token = await world.IssueAsync(item.Id);
        using var anonymous = world.Anonymous();

        // Act
        using var vtt = await anonymous.GetAsync($"/api/v1/items/{item.Id}/subtitles/0.vtt?token={token}", Cancel);
        using var srt = await anonymous.GetAsync($"/api/v1/items/{item.Id}/subtitles/0.srt?token={token}", Cancel);

        // Assert
        vtt.StatusCode.Should().Be(HttpStatusCode.OK);
        vtt.Content.Headers.ContentType!.MediaType.Should().Be("text/vtt");
        vtt.Headers.CacheControl!.NoCache.Should().BeTrue();
        (await vtt.Content.ReadAsStringAsync(Cancel)).Should().StartWith("WEBVTT").And.Contain(Croatian);
        srt.StatusCode.Should().Be(HttpStatusCode.OK);
        srt.Content.Headers.ContentType!.MediaType.Should().Be("application/x-subrip");
        (await srt.Content.ReadAsStringAsync(Cancel)).Should().Contain(Croatian);
    }

    /// <summary>Verifies that the access token of a signed-in profile works without a stream token.</summary>
    [Fact]
    public async Task Get_AccessToken_Works()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var item = await AddItemWithSidecarAsync(world, "Gamma.hr.srt", "subrip", "hrv", Encoding.UTF8.GetBytes($"1\n00:00:01,000 --> 00:00:02,000\n{Croatian}\n"));

        // Act
        using var response = await world.Client.GetAsync($"/api/v1/items/{item.Id}/subtitles/0.vtt", Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Verifies the refusals: no credentials is 401, a token for another item is 401, an unknown extension or track is 404, a picture subtitle is 422.</summary>
    [Fact]
    public async Task Get_BadRequests_AreRefusedWithTheRightStatus()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var item = await AddItemWithSidecarAsync(world, "Gamma.hr.srt", "subrip", "hrv", Encoding.UTF8.GetBytes("1\n00:00:01,000 --> 00:00:02,000\nA\n"));
        var other = await world.AddLocalItemAsync("Delta", "Delta/Delta.mkv");
        var picture = await AddItemWithSidecarAsync(world, "Pic.en.sup", "hdmv_pgs_subtitle", "eng", [0x50, 0x47, 0], title: "Pic", folder: "Pic");
        var token = await world.IssueAsync(item.Id);
        var otherToken = await world.IssueAsync(other.Id);
        var pictureToken = await world.IssueAsync(picture.Id);
        using var anonymous = world.Anonymous();

        // Act
        var noCredentials = await anonymous.GetAsync($"/api/v1/items/{item.Id}/subtitles/0.vtt", Cancel);
        var wrongItem = await anonymous.GetAsync($"/api/v1/items/{item.Id}/subtitles/0.vtt?token={otherToken}", Cancel);
        var badExtension = await anonymous.GetAsync($"/api/v1/items/{item.Id}/subtitles/0.txt?token={token}", Cancel);
        var noTrack = await anonymous.GetAsync($"/api/v1/items/{item.Id}/subtitles/7.vtt?token={token}", Cancel);
        var burnIn = await anonymous.GetAsync($"/api/v1/items/{picture.Id}/subtitles/0.vtt?token={pictureToken}", Cancel);

        // Assert
        noCredentials.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        wrongItem.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        badExtension.StatusCode.Should().Be(HttpStatusCode.NotFound);
        noTrack.StatusCode.Should().Be(HttpStatusCode.NotFound);
        burnIn.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    /// <summary>Verifies the access policy (D-13): a profile that may see no library gets 404 for an existing item, with a token issued for it or with its access token.</summary>
    [Fact]
    public async Task Get_ProfileWithoutAccessToTheLibrary_IsNotFound()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var item = await AddItemWithSidecarAsync(world, "Gamma.hr.srt", "subrip", "hrv", Encoding.UTF8.GetBytes("1\n00:00:01,000 --> 00:00:02,000\nA\n"));
        var guest = await world.GuestAsync();
        var guestStreamToken = await world.IssueAsync(item.Id, guest);
        using var anonymous = world.Anonymous();
        using var asGuest = world.WithToken(guest);

        // Act
        var withStreamToken = await anonymous.GetAsync($"/api/v1/items/{item.Id}/subtitles/0.vtt?token={guestStreamToken}", Cancel);
        var withAccessToken = await asGuest.GetAsync($"/api/v1/items/{item.Id}/subtitles/0.vtt", Cancel);

        // Assert
        withStreamToken.StatusCode.Should().Be(HttpStatusCode.NotFound);
        withAccessToken.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// Verifies that a sidecar that is a link to a file outside the library (SEC-R5, H1) is never served, and its contents
    /// never reach the client.
    /// </summary>
    [Fact]
    public async Task Get_SidecarLinkedOutOfTheLibrary_IsNotServed()
    {
        // Arrange
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating symbolic links on Windows needs a privilege the test account may not have.");
        const string Secret = "OUTSIDE-LIBRARY-MARKER-42";
        await using var world = await StreamWorld.StartAsync(_folder);
        var outside = Directory.CreateTempSubdirectory("stratos-subtitle-outside-").FullName;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(outside, "secrets.env"), Secret, Cancel);
            Directory.CreateDirectory(Path.Combine(_folder, "Gamma"));
            await File.WriteAllBytesAsync(Path.Combine(_folder, "Gamma", "Gamma.mkv"), [0, 0, 0, 0], Cancel);
            File.CreateSymbolicLink(Path.Combine(_folder, "Gamma", "Gamma.en.srt"), Path.Combine(outside, "secrets.env"));
            var item = await world.AddLocalItemAsync("Gamma", "Gamma/Gamma.mkv");
            var sidecar = new ExternalSubtitle(item.Id, "Gamma/Gamma.en.srt", "subrip", "eng", null, false, false, false, Secret.Length, _modified);
            await world.Services.GetRequiredService<IExternalSubtitleStore>().ReplaceAsync(item.Id, [sidecar], Cancel);

            // Act
            using var srt = await world.Client.GetAsync($"/api/v1/items/{item.Id}/subtitles/0.srt", Cancel);
            using var vtt = await world.Client.GetAsync($"/api/v1/items/{item.Id}/subtitles/0.vtt", Cancel);

            // Assert
            srt.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await srt.Content.ReadAsStringAsync(Cancel)).Should().NotContain(Secret);
            vtt.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await vtt.Content.ReadAsStringAsync(Cancel)).Should().NotContain(Secret);
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    private async Task<MediaItem> AddItemWithSidecarAsync(StreamWorld world, string fileName, string codec, string language, byte[] content, string title = "Gamma", string folder = "Gamma")
    {
        Directory.CreateDirectory(Path.Combine(_folder, folder));
        await File.WriteAllBytesAsync(Path.Combine(_folder, folder, title + ".mkv"), [0, 0, 0, 0], Cancel);
        await File.WriteAllBytesAsync(Path.Combine(_folder, folder, fileName), content, Cancel);
        var item = await world.AddLocalItemAsync(title, $"{folder}/{title}.mkv");
        var file = new ExternalSubtitle(item.Id, $"{folder}/{fileName}", codec, language, null, false, false, false, content.Length, _modified);
        await world.Services.GetRequiredService<IExternalSubtitleStore>().ReplaceAsync(item.Id, [file], Cancel);
        return item;
    }
}
