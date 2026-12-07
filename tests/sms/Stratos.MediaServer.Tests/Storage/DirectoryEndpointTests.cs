// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Serialization;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Tests.Storage;

/// <summary>Tests <c>GET /api/v1/system/directories</c> (LIB-02.3): the folder picker, for server admins only.</summary>
public sealed class DirectoryEndpointTests : IDisposable
{
    private const string GuestEmail = "guest@example.test";
    private const string GuestPassword = "Plava-Kruska-2027?";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-dirs-{Guid.NewGuid():N}");

    /// <summary>Creates a folder with one subfolder and one file.</summary>
    public DirectoryEndpointTests()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "Filmovi"));
        File.WriteAllText(Path.Combine(_folder, "readme.txt"), "x");
    }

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
    /// Verifies the admin's listing (folders only), the refusal of traversal in plain and encoded form, and that
    /// anyone else is turned away: 401 without a token, 403 for a profile that is not a server admin.
    /// </summary>
    [Fact]
    public async Task Directories_AdminAndOthers_ListsForAdminOnly()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var query = Uri.EscapeDataString(_folder);

        // Act
        var listing = await running.Client.GetFromJsonAsync<DirectoryListingDto>($"/api/v1/system/directories?path={query}", StratosJson.Options, Cancel);
        using var traversal = await running.Client.GetAsync($"/api/v1/system/directories?path={query}%2F..%2F..", Cancel);
        using var encodedTraversal = await running.Client.GetAsync($"/api/v1/system/directories?path={query}%2F%252e%252e", Cancel);
        using var relative = await running.Client.GetAsync("/api/v1/system/directories?path=tmp", Cancel);
        (await running.Client.PostAsJsonAsync("/api/v1/accounts", new CreateAccountRequest(GuestEmail, GuestPassword, "Gost"), StratosJson.Options, Cancel)).EnsureSuccessStatusCode();
        var guest = await SignInGuestAsync(running);
        using var asGuest = await SendAsync(running, guest.AccessToken, $"/api/v1/system/directories?path={query}");
        using var anonymous = await SendAsync(running, null, $"/api/v1/system/directories?path={query}");

        // Assert
        listing!.Path.Should().Be(_folder);
        listing.Directories.Should().ContainSingle().Which.Should().Be(new DirectoryEntryDto("Filmovi", Path.Combine(_folder, "Filmovi")));
        traversal.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        encodedTraversal.StatusCode.Should().Be(HttpStatusCode.NotFound, "'%2e%2e' arrives once decoded: a folder of that name, which does not exist");
        relative.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        asGuest.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private static async Task<TokenResponse> SignInGuestAsync(RunningHost running)
    {
        var login = new SignInRequest(GuestEmail, GuestPassword, new DeviceInfoDto(Guid.CreateVersion7(), "Phone", "SMP", "1.0"));
        using var client = running.NewClient();
        using var response = await client.PostAsJsonAsync("/api/v1/auth/sign-in", login, StratosJson.Options, Cancel);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
    }

    // Sends with an explicit token (or none), never with the admin token set on the shared client.
    private static async Task<HttpResponseMessage> SendAsync(RunningHost running, string? token, string url)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
        using var client = running.NewClient();
        return await client.SendAsync(request, Cancel);
    }
}
