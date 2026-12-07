// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;
using Stratos.MediaServer.Logging;

namespace Stratos.MediaServer.Tests.Streaming;

/// <summary>
/// Direct play end to end (STR-01): <c>GET</c>/<c>HEAD /api/v1/items/{id}/stream</c> with ranges from a local root and from a
/// non-local one, the stream token (valid, foreign, expired, of an ended sign-in), the visibility filter, the path guard,
/// and that the token never reaches the log.
/// </summary>
public sealed class StreamEndpointTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-stream-tests-{Guid.NewGuid():N}");
    private readonly string _outside = Path.Combine(Path.GetTempPath(), $"stratos-stream-outside-{Guid.NewGuid():N}");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var folder in new[] { _folder, _outside })
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    /// <summary>
    /// Verifies the local file with an access token: a range is 206 with exactly those bytes and a Content-Range, an open range
    /// runs to the end, the whole file is 200, HEAD has the headers and no body, and the type is Matroska's.
    /// </summary>
    [Fact]
    public async Task Stream_LocalFileWithAccessToken_ServesRanges()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var url = $"/api/v1/items/{world.LocalFilm.Id}/stream";

        // Act
        using var range = await GetAsync(world.Client, url, new RangeHeaderValue(100, 1123));
        using var tail = await GetAsync(world.Client, url, new RangeHeaderValue(StreamWorld.FileSize - 10, null));
        using var whole = await GetAsync(world.Client, url);
        using var head = await world.Client.SendAsync(new HttpRequestMessage(HttpMethod.Head, url), Cancel);

        // Assert
        range.StatusCode.Should().Be(HttpStatusCode.PartialContent);
        range.Content.Headers.ContentRange!.ToString().Should().Be($"bytes 100-1123/{StreamWorld.FileSize}");
        range.Content.Headers.ContentType!.MediaType.Should().Be("video/x-matroska");
        range.Headers.AcceptRanges.Should().Contain("bytes");
        (await range.Content.ReadAsByteArrayAsync(Cancel)).Should().Equal(world.LocalContent[100..1124]);
        (await tail.Content.ReadAsByteArrayAsync(Cancel)).Should().Equal(world.LocalContent[^10..]);
        whole.StatusCode.Should().Be(HttpStatusCode.OK);
        (await whole.Content.ReadAsByteArrayAsync(Cancel)).Should().Equal(world.LocalContent);
        head.StatusCode.Should().Be(HttpStatusCode.OK);
        head.Content.Headers.ContentLength.Should().Be(StreamWorld.FileSize);
        head.Headers.AcceptRanges.Should().Contain("bytes");
        (await head.Content.ReadAsByteArrayAsync(Cancel)).Should().BeEmpty();
    }

    /// <summary>
    /// Verifies the non-local root (the storage provider's stream, no path on this server): a range is 206 with the right bytes,
    /// read from the provider at the range's start rather than from the beginning, and an offline root is a 503.
    /// </summary>
    [Fact]
    public async Task Stream_NonLocalRoot_ServesRangesThroughTheProvider()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var url = $"/api/v1/items/{world.RemoteFilm.Id}/stream?token={await world.IssueAsync(world.RemoteFilm.Id)}";
        using var anonymous = world.Anonymous();

        // Act
        using var range = await GetAsync(anonymous, url, new RangeHeaderValue(40_000, 40_999));
        world.Remote.Offline = true;
        using var offline = await GetAsync(anonymous, url, new RangeHeaderValue(0, 9));

        // Assert
        range.StatusCode.Should().Be(HttpStatusCode.PartialContent);
        range.Content.Headers.ContentType!.MediaType.Should().Be("video/mp4");
        (await range.Content.ReadAsByteArrayAsync(Cancel)).Should().Equal(world.RemoteContent[40_000..41_000]);
        world.Remote.ReadPositions.Should().Contain(40_000).And.NotContain(0);
        offline.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    /// <summary>
    /// Verifies the stream token: it opens the file without any header; a token for another item, a changed token, two tokens,
    /// no credentials at all, and an expired token (the clock moved past 12 hours) are all 401.
    /// </summary>
    [Fact]
    public async Task Stream_StreamToken_OpensOnlyItsItemUntilItExpires()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var token = await world.IssueAsync(world.LocalFilm.Id);
        var foreign = await world.IssueAsync(world.RemoteFilm.Id);
        var changed = token[..^2] + (token[^2] == 'A' ? 'B' : 'A') + token[^1];
        var url = $"/api/v1/items/{world.LocalFilm.Id}/stream";
        using var anonymous = world.Anonymous();

        // Act
        using var valid = await GetAsync(anonymous, $"{url}?token={token}", new RangeHeaderValue(0, 15));
        using var otherItem = await GetAsync(anonymous, $"{url}?token={foreign}");
        using var tampered = await GetAsync(anonymous, $"{url}?token={changed}");
        using var twice = await GetAsync(anonymous, $"{url}?token={token}&token={token}");
        using var none = await GetAsync(anonymous, url);
        world.Clock.Advance(TimeSpan.FromHours(12) + TimeSpan.FromMinutes(1));
        using var expired = await GetAsync(anonymous, $"{url}?token={token}");

        // Assert
        valid.StatusCode.Should().Be(HttpStatusCode.PartialContent);
        (await valid.Content.ReadAsByteArrayAsync(Cancel)).Should().Equal(world.LocalContent[..16]);
        otherItem.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        tampered.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        twice.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        none.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        expired.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await expired.Content.ReadAsStringAsync(Cancel)).Should().Contain("auth.tokenExpired");
    }

    /// <summary>Verifies that signing out ends the stream tokens of that sign-in at once (STR-01.2, AUTH-04.3).</summary>
    [Fact]
    public async Task Stream_AfterSignOut_TokenIsRefused()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var url = $"/api/v1/items/{world.LocalFilm.Id}/stream?token={await world.IssueAsync(world.LocalFilm.Id)}";
        using var anonymous = world.Anonymous();
        using var before = await GetAsync(anonymous, url, new RangeHeaderValue(0, 0));

        // Act
        using (var logout = await world.Client.PostAsync("/api/v1/auth/sign-out", null, Cancel))
        {
            logout.IsSuccessStatusCode.Should().BeTrue();
        }

        using var after = await GetAsync(anonymous, url, new RangeHeaderValue(0, 0));

        // Assert
        before.StatusCode.Should().Be(HttpStatusCode.PartialContent);
        after.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Verifies the visibility filter (D-13): a profile that may see no library gets 404 for the file, with its access token and
    /// even with a stream token issued for its own profile, exactly as for an item that does not exist.
    /// </summary>
    [Fact]
    public async Task Stream_HiddenItem_IsNotFound()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var guestToken = await world.GuestAsync();
        using var guest = world.WithToken(guestToken);
        var streamToken = await world.IssueAsync(world.LocalFilm.Id, guestToken);

        // Act
        using var withAccessToken = await GetAsync(guest, $"/api/v1/items/{world.LocalFilm.Id}/stream");
        using var withStreamToken = await GetAsync(world.Anonymous(), $"/api/v1/items/{world.LocalFilm.Id}/stream?token={streamToken}");
        using var missing = await GetAsync(world.Client, $"/api/v1/items/{Guid.CreateVersion7()}/stream");

        // Assert
        withAccessToken.StatusCode.Should().Be(HttpStatusCode.NotFound);
        withStreamToken.StatusCode.Should().Be(HttpStatusCode.NotFound);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await withAccessToken.Content.ReadAsStringAsync(Cancel)).Should().Contain("mediaItem.notFound");
    }

    /// <summary>
    /// Verifies the path guard (STR-01.3): a file in the library that is a link to a file outside every library root is a 404,
    /// and its content is never sent; an item whose file is gone is a 404 too.
    /// </summary>
    [Fact]
    public async Task Stream_LinkLeadingOutsideTheLibrary_IsNotFound()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        Directory.CreateDirectory(_outside);
        var secret = Path.Combine(_outside, "secret.mkv");
        await File.WriteAllTextAsync(secret, "not for clients", Cancel);
        Directory.CreateDirectory(Path.Combine(_folder, "Escape (2002)"));
        File.CreateSymbolicLink(Path.Combine(_folder, "Escape (2002)", "Escape (2002).mkv"), secret);
        var escape = await world.AddLocalItemAsync("Escape", "Escape (2002)/Escape (2002).mkv");
        var gone = await world.AddLocalItemAsync("Gone", "Gone (2003)/Gone (2003).mkv");

        // A '..' after a link in the target goes up from where that link leads, not to the decoy beside it (SEC-06).
        Directory.CreateDirectory(Path.Combine(_outside, "sub"));
        Directory.CreateSymbolicLink(Path.Combine(_folder, "Escape (2002)", "evil"), Path.Combine(_outside, "sub"));
        await File.WriteAllTextAsync(Path.Combine(_folder, "Escape (2002)", "secret.mkv"), "decoy", Cancel);
        File.CreateSymbolicLink(Path.Combine(_folder, "Escape (2002)", "Up.mkv"), "evil/../secret.mkv");
        var up = await world.AddLocalItemAsync("Up", "Escape (2002)/Up.mkv");

        // Act
        using var linked = await GetAsync(world.Client, $"/api/v1/items/{escape.Id}/stream");
        using var missing = await GetAsync(world.Client, $"/api/v1/items/{gone.Id}/stream");
        using var upward = await GetAsync(world.Client, $"/api/v1/items/{up.Id}/stream");

        // Assert
        linked.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await linked.Content.ReadAsStringAsync(Cancel)).Should().NotContain("not for clients");
        upward.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await upward.Content.ReadAsStringAsync(Cancel)).Should().NotContain("not for clients");
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// Verifies that the stream token never reaches the log, with every category at Trace (ASP.NET's request lines included,
    /// which quote the URL and are held at Warning in code), for a success, a 401 and a 404.
    /// </summary>
    [Fact]
    public async Task Stream_TokenInQuery_IsNeverLogged()
    {
        // Arrange
        using var logs = new CollectingLoggerProvider();
        await using var world = await StreamWorld.StartAsync(_folder, logs, "--Logging:LogLevel:Default=Trace", "--Logging:LogLevel:Microsoft.AspNetCore=Trace");
        var token = await world.IssueAsync(world.LocalFilm.Id);
        using var anonymous = world.Anonymous();

        // Act
        using var ok = await GetAsync(anonymous, $"/api/v1/items/{world.LocalFilm.Id}/stream?token={token}", new RangeHeaderValue(0, 0));
        using var foreign = await GetAsync(anonymous, $"/api/v1/items/{world.RemoteFilm.Id}/stream?token={token}");
        using var unknownRoute = await GetAsync(anonymous, $"/api/v1/items/{world.LocalFilm.Id}/nothing?token={token}");

        // Assert
        ok.StatusCode.Should().Be(HttpStatusCode.PartialContent);
        foreign.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        logs.Entries.Should().Contain(entry => entry.Level == LogLevel.Trace, "the test must really log at Trace");
        logs.Entries.Should().NotContain(entry => entry.Category == LoggingExtensions.RequestLineCategory && entry.Level < LogLevel.Warning);
        logs.Entries.Should().NotContain(entry => entry.Message.Contains(token, StringComparison.Ordinal));
        logs.Entries.Should().NotContain(entry => entry.Exception != null && entry.Exception.ToString().Contains(token, StringComparison.Ordinal));
    }

    private static Task<HttpResponseMessage> GetAsync(HttpClient client, string url, RangeHeaderValue? range = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Range = range;
        return client.SendAsync(request, Cancel);
    }
}
