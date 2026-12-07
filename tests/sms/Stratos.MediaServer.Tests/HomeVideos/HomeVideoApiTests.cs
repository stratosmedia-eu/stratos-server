// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.HomeVideos;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.HomeVideos;

/// <summary>
/// Tests home-video libraries through the API (HOMEVID-01): private to the owning account, shared only by it, content
/// locked. The database contract (HomeVideoVisibilityContract) covers every query; this covers the routes.
/// </summary>
public sealed class HomeVideoApiTests : IDisposable
{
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
    /// Verifies that another account that sees all libraries sees nothing of a home-video library, may not share it, and
    /// sees it once the owner shares it; that no other library may take its folder; and that its content cannot be changed.
    /// </summary>
    [Fact]
    public async Task HomeVideos_NotYetShared_PrivateUntilTheOwnerShares()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        using var created = await running.Client.PostAsJsonAsync(
            "/api/v1/libraries", new CreateLibraryRequest("Kućni videi", MediaType.Video, [new LibraryRootDto(StorageKind.Local, Folder())], LibraryContent.HomeVideos), StratosJson.Options, Cancel);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var library = await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel);
        var libraryId = library?.Id ?? Guid.Empty;
        using var sameFolder = await running.Client.PostAsJsonAsync(
            "/api/v1/libraries", new CreateLibraryRequest("Filmovi", MediaType.Video, library?.Roots ?? [], Stratos.Sdk.Libraries.LibraryContent.Films), StratosJson.Options, Cancel);
        var (guestId, guestToken) = await CreateGuestWithAllLibrariesAsync(running);
        using var guest = running.NewClient();
        guest.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", guestToken);

        // Act: before sharing.
        var listedBefore = await guest.GetFromJsonAsync<IReadOnlyList<LibraryDto>>("/api/v1/libraries", StratosJson.Options, Cancel);
        using var detailBefore = await guest.GetAsync($"/api/v1/libraries/{libraryId}", Cancel);
        using var itemsBefore = await guest.GetAsync($"/api/v1/libraries/{libraryId}/items", Cancel);
        using var guestShares = await guest.PutAsJsonAsync($"/api/v1/libraries/{libraryId}/shares", new LibrarySharesDto([guestId]), StratosJson.Options, Cancel);
        var sharesBefore = await running.Client.GetFromJsonAsync<LibrarySharesDto>($"/api/v1/libraries/{libraryId}/shares", StratosJson.Options, Cancel);

        // Act: the owner shares, then tries to turn it into an ordinary library.
        using var shared = await running.Client.PutAsJsonAsync($"/api/v1/libraries/{libraryId}/shares", new LibrarySharesDto([guestId]), StratosJson.Options, Cancel);
        var listedAfter = await guest.GetFromJsonAsync<IReadOnlyList<LibraryDto>>("/api/v1/libraries", StratosJson.Options, Cancel);
        var homeVideos = await guest.GetFromJsonAsync<IReadOnlyList<HomeVideoFolderDto>>("/api/v1/home-videos", StratosJson.Options, Cancel);
        using var unlocked = await running.Client.PutAsJsonAsync(
            $"/api/v1/libraries/{libraryId}", new UpdateLibraryRequest("Kućni videi", library?.Roots ?? [], Content: LibraryContent.Films), StratosJson.Options, Cancel);

        // Assert
        library?.OwnerAccountId.Should().NotBeNull();
        sameFolder.StatusCode.Should().Be(HttpStatusCode.Conflict, "no other library may scan the home videos' folder");
        listedBefore.Should().NotContain(each => each.Id == libraryId);
        detailBefore.StatusCode.Should().Be(HttpStatusCode.NotFound);
        itemsBefore.StatusCode.Should().Be(HttpStatusCode.NotFound);
        guestShares.StatusCode.Should().Be(HttpStatusCode.NotFound, "another account learns nothing of the library");
        sharesBefore?.AccountIds.Should().BeEmpty();
        shared.StatusCode.Should().Be(HttpStatusCode.OK);
        (await shared.Content.ReadFromJsonAsync<LibrarySharesDto>(StratosJson.Options, Cancel))?.AccountIds.Should().Equal(guestId);
        listedAfter.Should().Contain(each => each.Id == libraryId);
        homeVideos.Should().BeEmpty("nothing was scanned yet");
        unlocked.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    /// <summary>Verifies that the shares of a library that is not home videos answer 404, as for a library that does not exist.</summary>
    [Fact]
    public async Task Shares_OrdinaryLibrary_AnswersNotFound()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        using var created = await running.Client.PostAsJsonAsync(
            "/api/v1/libraries", new CreateLibraryRequest("Filmovi", MediaType.Video, [new LibraryRootDto(StorageKind.Local, Folder())], Stratos.Sdk.Libraries.LibraryContent.Films), StratosJson.Options, Cancel);
        var library = await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel);

        // Act
        using var shares = await running.Client.GetAsync($"/api/v1/libraries/{library?.Id}/shares", Cancel);

        // Assert
        shares.StatusCode.Should().Be(HttpStatusCode.NotFound);
        library?.OwnerAccountId.Should().BeNull();
    }

    private static async Task<(Guid Id, string Token)> CreateGuestWithAllLibrariesAsync(RunningHost running)
    {
        const string email = "guest@example.test";
        using var created = await running.Client.PostAsJsonAsync("/api/v1/accounts", new CreateAccountRequest(email, GuestPassword, "Gost"), StratosJson.Options, Cancel);
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<AccountDto>(StratosJson.Options, Cancel))?.Id ?? Guid.Empty;
        using var access = await running.Client.PutAsJsonAsync($"/api/v1/accounts/{id}/libraries", new SetLibraryAccessRequest(true, []), StratosJson.Options, Cancel);
        access.EnsureSuccessStatusCode();
        using var anonymous = running.NewClient();
        var login = new SignInRequest(email, GuestPassword, new DeviceInfoDto(Guid.CreateVersion7(), "Phone", "SMP", "1.0"));
        using var signedIn = await anonymous.PostAsJsonAsync("/api/v1/auth/sign-in", login, StratosJson.Options, Cancel);
        signedIn.EnsureSuccessStatusCode();
        var tokens = await signedIn.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel);
        return (id, tokens?.AccessToken ?? string.Empty);
    }

    private string Folder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "stratos-tests", Guid.CreateVersion7().ToString("N"));
        Directory.CreateDirectory(folder);
        _folders.Add(folder);
        return folder;
    }
}
