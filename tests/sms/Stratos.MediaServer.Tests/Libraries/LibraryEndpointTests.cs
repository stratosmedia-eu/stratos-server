// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Stratos.Core.Libraries;
using Stratos.Core.Storage;
using Stratos.Core.Items;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Errors;
using Stratos.Sdk.Items;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Libraries;

/// <summary>Tests <c>/api/v1/libraries</c> (LIB-01): management by the server admin and the access filter for everyone else.</summary>
public sealed class LibraryEndpointTests : IDisposable
{
    private const string GuestEmail = "guest@example.test";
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
    /// Verifies create, read, rename, and delete as the server admin: 201 with Location and roots with identifiers,
    /// a duplicate name is a 409, an unknown library a 404, and the plugin id is not part of the body.
    /// </summary>
    [Fact]
    public async Task Libraries_ServerAdmin_CreatesReadsRenamesAndDeletes()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var folder = NewFolder();

        // Act
        using var created = await running.Client.PostAsJsonAsync("/api/v1/libraries", Create("Filmovi", folder), StratosJson.Options, Cancel);
        var library = (await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
        using var duplicate = await running.Client.PostAsJsonAsync("/api/v1/libraries", Create("Filmovi", NewFolder()), StratosJson.Options, Cancel);
        var listed = await running.Client.GetFromJsonAsync<LibraryDto[]>("/api/v1/libraries", StratosJson.Options, Cancel);
        var fetched = await running.Client.GetFromJsonAsync<LibraryDto>($"/api/v1/libraries/{library.Id}", StratosJson.Options, Cancel);
        using var renamed = await running.Client.PutAsJsonAsync($"/api/v1/libraries/{library.Id}", new UpdateLibraryRequest("Filmovi 2", library.Roots!), StratosJson.Options, Cancel);
        var afterRename = (await renamed.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
        using var rawBody = await running.Client.GetAsync($"/api/v1/libraries/{library.Id}", Cancel);
        using var deleted = await running.Client.DeleteAsync($"/api/v1/libraries/{library.Id}", Cancel);
        using var gone = await running.Client.GetAsync($"/api/v1/libraries/{library.Id}", Cancel);
        using var deleteAgain = await running.Client.DeleteAsync($"/api/v1/libraries/{library.Id}", Cancel);
        using var renameGone = await running.Client.PutAsJsonAsync($"/api/v1/libraries/{library.Id}", new UpdateLibraryRequest("X", library.Roots!), StratosJson.Options, Cancel);

        // Assert
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        created.Headers.Location!.OriginalString.Should().Be($"/api/v1/libraries/{library.Id}");
        library.Roots.Should().ContainSingle().Which.Should().Match<LibraryRootDto>(root => root.Location == folder && root.Id != null);
        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);
        listed!.Select(each => each.Id).Should().Equal(library.Id);
        fetched!.Roots.Should().BeEquivalentTo(library.Roots);
        afterRename.Name.Should().Be("Filmovi 2");
        afterRename.Roots.Should().BeEquivalentTo(library.Roots);
        (await rawBody.Content.ReadAsStringAsync(Cancel)).Should().NotContainEquivalentOf("pluginId");
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        gone.StatusCode.Should().Be(HttpStatusCode.NotFound);
        deleteAgain.StatusCode.Should().Be(HttpStatusCode.NotFound);
        renameGone.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>
    /// Verifies that a media type without an enabled plugin is a 422 with the code and the unprocessable problem type:
    /// here audiobooks, whose plugin a deployment switched off.
    /// </summary>
    [Fact]
    public async Task Create_MediaTypeWithoutPlugin_Returns422()
    {
        // Arrange
        using var host = TestHost.Create("--Plugins:audiobooks:Enabled=false");
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);

        // Act
        using var response = await running.Client.PostAsJsonAsync("/api/v1/libraries", new CreateLibraryRequest("Zvučne knjige", MediaType.Audiobook, [new LibraryRootDto(StorageKind.Local, NewFolder())]), StratosJson.Options, Cancel);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsDto>(StratosJson.Options, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        problem!.Type.Should().Be(ProblemTypes.Unprocessable);
        problem.Extensions!["code"].GetString().Should().Be("library.mediaTypeUnavailable");
    }

    /// <summary>
    /// Verifies that a video library needs an explicit content selection, and that valid content is changed only when an update names one.
    /// </summary>
    [Fact]
    public async Task Libraries_ContentIsRequiredAndFollowsCreateAndUpdate()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);

        // Act
        using var missing = await running.Client.PostAsJsonAsync("/api/v1/libraries", new CreateLibraryRequest("Missing", MediaType.Video, [new LibraryRootDto(StorageKind.Local, NewFolder())]), StratosJson.Options, Cancel);
        using var films = await running.Client.PostAsJsonAsync(
            "/api/v1/libraries", new CreateLibraryRequest("Films", MediaType.Video, [new LibraryRootDto(StorageKind.Local, NewFolder())], LibraryContent.Films), StratosJson.Options, Cancel);
        var filmsLibrary = (await films.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
        using var unknown = await running.Client.PostAsync(
            "/api/v1/libraries",
            new StringContent($$"""{ "name": "Odd", "mediaType": "video", "roots": [ { "kind": "local", "location": "{{NewFolder().Replace("\\", "/")}}" } ], "content": "everything" }""", System.Text.Encoding.UTF8, "application/json"),
            Cancel);
        using var kept = await running.Client.PutAsJsonAsync($"/api/v1/libraries/{filmsLibrary.Id}", new UpdateLibraryRequest("Films", filmsLibrary.Roots!), StratosJson.Options, Cancel);
        using var changed = await running.Client.PutAsJsonAsync(
            $"/api/v1/libraries/{filmsLibrary.Id}", new UpdateLibraryRequest("Films", filmsLibrary.Roots!, Content: LibraryContent.Series), StratosJson.Options, Cancel);
        var afterKept = (await kept.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
        var afterChange = (await changed.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
        var raw = await running.Client.GetStringAsync($"/api/v1/libraries/{filmsLibrary.Id}", Cancel);

        // Assert
        missing.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        filmsLibrary.Content.Should().Be(LibraryContent.Films);
        unknown.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        afterKept.Content.Should().Be(LibraryContent.Films);
        afterChange.Content.Should().Be(LibraryContent.Series);
        raw.Should().Contain("\"content\":\"series\"");
    }

    /// <summary>Verifies that a disabled Video plugin makes Video libraries unavailable too.</summary>
    [Fact]
    public async Task Create_VideoPluginDisabled_Returns422()
    {
        // Arrange
        using var host = TestHost.Create("--Plugins:video:Enabled=false");
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);

        // Act
        using var response = await running.Client.PostAsJsonAsync("/api/v1/libraries", Create("Filmovi", NewFolder()), StratosJson.Options, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    /// <summary>Verifies invalid bodies: no root, a relative path, and a name that is only white space are 400s.</summary>
    [Fact]
    public async Task Create_InvalidBody_Returns400()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);

        // Act
        using var noRoot = await running.Client.PostAsJsonAsync("/api/v1/libraries", new CreateLibraryRequest("Filmovi", MediaType.Video, [], Stratos.Sdk.Libraries.LibraryContent.Films), StratosJson.Options, Cancel);
        using var relative = await running.Client.PostAsJsonAsync("/api/v1/libraries", Create("Filmovi", "relative/path"), StratosJson.Options, Cancel);
        using var blank = await running.Client.PostAsJsonAsync("/api/v1/libraries", Create("  ", NewFolder()), StratosJson.Options, Cancel);

        // Assert
        noRoot.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        relative.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        blank.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// Verifies root removal (LIB-01.1): an offline root is refused, a root with items needs the confirmation and the
    /// refusal reports how many items would go, the confirmation deletes them, and the other root keeps its items.
    /// </summary>
    [Fact]
    public async Task Update_RemovingRoots_GuardsItemsAndOfflineRoots()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var (kept, removed) = (NewFolder(), NewFolder());
        using var created = await running.Client.PostAsJsonAsync(
            "/api/v1/libraries", new CreateLibraryRequest("Filmovi", MediaType.Video, [new LibraryRootDto(StorageKind.Local, kept), new LibraryRootDto(StorageKind.Local, removed)], LibraryContent.Films), StratosJson.Options, Cancel);
        var library = (await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
        var keptRoot = library.Roots!.Single(root => root.Location == kept);
        var removedRoot = library.Roots!.Single(root => root.Location == removed);
        await SeedItemAsync(running, library.Id, keptRoot.Id!.Value);
        await SeedItemAsync(running, library.Id, removedRoot.Id!.Value);
        await SeedItemAsync(running, library.Id, removedRoot.Id!.Value);
        var keepOnly = new UpdateLibraryRequest("Filmovi", [new LibraryRootDto(StorageKind.Local, kept)]);

        // Act
        Directory.Delete(removed);
        using var offline = await running.Client.PutAsJsonAsync($"/api/v1/libraries/{library.Id}", keepOnly with { ConfirmItemRemoval = true }, StratosJson.Options, Cancel);
        var offlineProblem = await offline.Content.ReadFromJsonAsync<ProblemDetailsDto>(StratosJson.Options, Cancel);
        Directory.CreateDirectory(removed);
        using var unconfirmed = await running.Client.PutAsJsonAsync($"/api/v1/libraries/{library.Id}", keepOnly, StratosJson.Options, Cancel);
        var unconfirmedProblem = await unconfirmed.Content.ReadFromJsonAsync<ProblemDetailsDto>(StratosJson.Options, Cancel);
        var untouched = await running.Client.GetFromJsonAsync<PagedResult<MediaItemSummaryDto>>($"/api/v1/libraries/{library.Id}/items", StratosJson.Options, Cancel);
        using var confirmed = await running.Client.PutAsJsonAsync($"/api/v1/libraries/{library.Id}", keepOnly with { ConfirmItemRemoval = true }, StratosJson.Options, Cancel);
        var afterRemoval = (await confirmed.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
        var remaining = await running.Client.GetFromJsonAsync<PagedResult<MediaItemSummaryDto>>($"/api/v1/libraries/{library.Id}/items", StratosJson.Options, Cancel);

        // Assert
        offline.StatusCode.Should().Be(HttpStatusCode.Conflict);
        offlineProblem!.Extensions!["code"].GetString().Should().Be("library.rootOffline");
        unconfirmed.StatusCode.Should().Be(HttpStatusCode.Conflict);
        unconfirmedProblem!.Extensions!["code"].GetString().Should().Be("library.rootRemovalUnconfirmed");
        unconfirmedProblem.Extensions["itemsToRemove"].GetInt64().Should().Be(2);
        unconfirmedProblem.Detail.Should().Contain("2 items");
        untouched!.TotalItems.Should().Be(3);
        confirmed.StatusCode.Should().Be(HttpStatusCode.OK);
        afterRemoval.Roots.Should().ContainSingle().Which.Id.Should().Be(keptRoot.Id);
        remaining!.TotalItems.Should().Be(1);
    }

    /// <summary>
    /// Verifies the access filter (D-13): a guest sees no library until it is given one; then it sees it without roots, and
    /// the library and its items are a 404 for a guest that was not given it, exactly like a missing library.
    /// </summary>
    [Fact]
    public async Task Libraries_Guest_SeesOnlyGivenLibrariesWithoutRoots()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var given = await CreateLibraryAsync(running, "Dana");
        var hidden = await CreateLibraryAsync(running, "Skrivena");
        var root = given.Roots![0].Id!.Value;
        await SeedItemAsync(running, given.Id, root);
        using var account = await running.Client.PostAsJsonAsync("/api/v1/accounts", new CreateAccountRequest(GuestEmail, GuestPassword, "Gost"), StratosJson.Options, Cancel);
        var guestAccount = (await account.Content.ReadFromJsonAsync<AccountDto>(StratosJson.Options, Cancel))!;
        var guest = await SignInGuestAsync(running);

        // Act
        var before = await GetAsync<LibraryDto[]>(running, guest, "/api/v1/libraries");
        (await running.Client.PutAsJsonAsync($"/api/v1/accounts/{guestAccount.Id}/libraries", new SetLibraryAccessRequest(false, [given.Id]), StratosJson.Options, Cancel)).EnsureSuccessStatusCode();
        var after = await GetAsync<LibraryDto[]>(running, guest, "/api/v1/libraries");
        var one = await GetAsync<LibraryDto>(running, guest, $"/api/v1/libraries/{given.Id}");
        var items = await GetAsync<PagedResult<MediaItemSummaryDto>>(running, guest, $"/api/v1/libraries/{given.Id}/items");
        using var hiddenLibrary = await SendAsync(running, guest, HttpMethod.Get, $"/api/v1/libraries/{hidden.Id}");
        using var hiddenItems = await SendAsync(running, guest, HttpMethod.Get, $"/api/v1/libraries/{hidden.Id}/items");
        using var missingItems = await SendAsync(running, guest, HttpMethod.Get, $"/api/v1/libraries/{Guid.CreateVersion7()}/items");
        var adminList = await running.Client.GetFromJsonAsync<LibraryDto[]>("/api/v1/libraries", StratosJson.Options, Cancel);

        // Assert
        before.Should().BeEmpty();
        after.Select(each => each.Id).Should().Equal(given.Id);
        after[0].Roots.Should().BeNull();
        one.Roots.Should().BeNull();
        items.TotalItems.Should().Be(1);
        hiddenLibrary.StatusCode.Should().Be(HttpStatusCode.NotFound);
        hiddenItems.StatusCode.Should().Be(HttpStatusCode.NotFound);
        missingItems.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await hiddenItems.Content.ReadAsStringAsync(Cancel)).Should().Contain("library.notFound");
        adminList!.Should().HaveCount(2).And.OnlyContain(each => each.Roots != null);
    }

    /// <summary>Verifies that the writes are for server admins only: a guest gets 403 and a request without a token 401.</summary>
    [Fact]
    public async Task Writes_NotServerAdmin_AreRefused()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var library = await CreateLibraryAsync(running, "Filmovi");
        (await running.Client.PostAsJsonAsync("/api/v1/accounts", new CreateAccountRequest(GuestEmail, GuestPassword, "Gost"), StratosJson.Options, Cancel)).EnsureSuccessStatusCode();
        var guest = await SignInGuestAsync(running);
        var create = Create("Nova", NewFolder());

        // Act
        using var post = await SendAsync(running, guest, HttpMethod.Post, "/api/v1/libraries", create);
        using var put = await SendAsync(running, guest, HttpMethod.Put, $"/api/v1/libraries/{library.Id}", new UpdateLibraryRequest("X", library.Roots!));
        using var delete = await SendAsync(running, guest, HttpMethod.Delete, $"/api/v1/libraries/{library.Id}");
        using var anonymous = await SendAsync(running, null, HttpMethod.Get, "/api/v1/libraries");

        // Assert
        post.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        put.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        delete.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies the paging of the items: totals, a second page, and 400 for values out of range.</summary>
    [Fact]
    public async Task ListItems_Paged_ReturnsPagesAndRejectsBadValues()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var library = await CreateLibraryAsync(running, "Filmovi");
        for (var i = 0; i < 3; i++)
        {
            await SeedItemAsync(running, library.Id, library.Roots![0].Id!.Value);
        }

        // Act
        var first = await running.Client.GetFromJsonAsync<PagedResult<MediaItemSummaryDto>>($"/api/v1/libraries/{library.Id}/items?page=1&pageSize=2", StratosJson.Options, Cancel);
        var second = await running.Client.GetFromJsonAsync<PagedResult<MediaItemSummaryDto>>($"/api/v1/libraries/{library.Id}/items?page=2&pageSize=2", StratosJson.Options, Cancel);
        using var zero = await running.Client.GetAsync($"/api/v1/libraries/{library.Id}/items?page=0", Cancel);
        using var tooBig = await running.Client.GetAsync($"/api/v1/libraries/{library.Id}/items?pageSize=101", Cancel);

        // Assert
        first!.Items.Should().HaveCount(2);
        (first.TotalItems, first.TotalPages).Should().Be((3, 2));
        second!.Items.Should().HaveCount(1);
        zero.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        tooBig.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// Verifies the logon of a network share (GAPS #26): the body stores it, no response (create, read, list, update) carries the
    /// user name or password, nothing of it reaches a log, removing the logon or the library deletes the stored secret, and a
    /// wrong reference reads as no credentials.
    /// </summary>
    [Fact]
    public async Task Libraries_SmbRootWithLogon_StoresItAndNeverReturnsOrLogsIt()
    {
        // Arrange
        const string userName = "ana-nas-user";
        const string password = "Z4pt-Tajna-9981";
        using var host = TestHost.Create();
        using var logs = new CollectingLoggerProvider();
        host.Builder.Logging.AddProvider(logs);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var request = new CreateLibraryRequest("Film NAS", MediaType.Video, [new LibraryRootDto(StorageKind.Smb, "smb://nas.example.test/film", Logon: new RootLogonDto(userName, password))], LibraryContent.Films);

        // Act
        using var created = await running.Client.PostAsJsonAsync("/api/v1/libraries", request, StratosJson.Options, Cancel);
        var createdBody = await created.Content.ReadAsStringAsync(Cancel);
        var library = System.Text.Json.JsonSerializer.Deserialize<LibraryDto>(createdBody, StratosJson.Options)!;
        var fetchedBody = await running.Client.GetStringAsync($"/api/v1/libraries/{library.Id}", Cancel);
        var listedBody = await running.Client.GetStringAsync("/api/v1/libraries", Cancel);
        await using var scope = running.App.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IStorageCredentialStore>();
        var repository = scope.ServiceProvider.GetRequiredService<ILibraryRepository>();
        var root = (await repository.GetRootAsync(library.Roots!.Single().Id!.Value, Cancel))!;
        var stored = await store.FindAsync(root.CredentialsRef!, Cancel);
        var resolved = await scope.ServiceProvider.GetRequiredService<IStorageRootResolver>().ResolveAsync(root, Cancel);
        var wrong = await scope.ServiceProvider.GetRequiredService<IStorageRootResolver>().ResolveAsync(root with { CredentialsRef = Guid.CreateVersion7().ToString("N") }, Cancel);
        using var renamed = await running.Client.PutAsJsonAsync($"/api/v1/libraries/{library.Id}", new UpdateLibraryRequest("Film NAS 2", library.Roots!), StratosJson.Options, Cancel);
        var renamedBody = await renamed.Content.ReadAsStringAsync(Cancel);
        var keptAfterRename = await store.FindAsync(root.CredentialsRef!, Cancel);
        using var cleared = await running.Client.PutAsJsonAsync($"/api/v1/libraries/{library.Id}", new UpdateLibraryRequest("Film NAS 2", [library.Roots!.Single() with { RemoveLogon = true }]), StratosJson.Options, Cancel);
        var clearedLibrary = System.Text.Json.JsonSerializer.Deserialize<LibraryDto>(await cleared.Content.ReadAsStringAsync(Cancel), StratosJson.Options)!;
        var afterClear = await store.FindAsync(root.CredentialsRef!, Cancel);

        // Assert
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        library.Roots!.Single().HasCredentials.Should().BeTrue();
        new[] { createdBody, fetchedBody, listedBody, renamedBody }.Should().AllSatisfy(body =>
        {
            body.Should().NotContain(password).And.NotContain(userName).And.NotContain(root.CredentialsRef!).And.NotContainEquivalentOf("logon");
            body.Should().Contain("\"hasCredentials\":true");
        });
        stored.Should().Be(new StorageCredentials(userName, password));
        resolved.Credentials.Should().Be(stored);
        wrong.Credentials.Should().BeNull();
        keptAfterRename.Should().NotBeNull();
        cleared.StatusCode.Should().Be(HttpStatusCode.OK);
        clearedLibrary.Roots!.Single().HasCredentials.Should().BeFalse();
        afterClear.Should().BeNull();
        logs.Entries.Should().NotContain(entry => entry.Message.Contains(password, StringComparison.Ordinal)
            || entry.Message.Contains(userName, StringComparison.Ordinal)
            || (entry.Exception != null && entry.Exception.ToString().Contains(password, StringComparison.Ordinal)));
    }

    /// <summary>Verifies that deleting a library deletes the logon stored for its network root.</summary>
    [Fact]
    public async Task Libraries_DeleteSmbLibraryWithLogon_DeletesTheStoredSecret()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var request = new CreateLibraryRequest("Film NAS", MediaType.Video, [new LibraryRootDto(StorageKind.Smb, "smb://nas.example.test/film", Logon: new RootLogonDto("ana", "tajna"))], LibraryContent.Films);
        using var created = await running.Client.PostAsJsonAsync("/api/v1/libraries", request, StratosJson.Options, Cancel);
        var library = (await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
        await using var scope = running.App.Services.CreateAsyncScope();
        var reference = (await scope.ServiceProvider.GetRequiredService<ILibraryRepository>().GetRootAsync(library.Roots!.Single().Id!.Value, Cancel))!.CredentialsRef!;
        var store = scope.ServiceProvider.GetRequiredService<IStorageCredentialStore>();
        var before = await store.FindAsync(reference, Cancel);

        // Act
        using var deleted = await running.Client.DeleteAsync($"/api/v1/libraries/{library.Id}", Cancel);
        var after = await store.FindAsync(reference, Cancel);

        // Assert
        before.Should().NotBeNull();
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        after.Should().BeNull();
    }

    private static CreateLibraryRequest Create(string name, string location) =>
        new(name, MediaType.Video, [new LibraryRootDto(StorageKind.Local, location)], LibraryContent.Films);

    private static async Task<LibraryDto> CreateLibraryAsync(RunningHost running, string name, string? location = null)
    {
        location ??= Path.Combine(Path.GetTempPath(), "stratos-tests", Guid.CreateVersion7().ToString("N"));
        Directory.CreateDirectory(location);
        using var response = await running.Client.PostAsJsonAsync("/api/v1/libraries", Create(name, location), StratosJson.Options, Cancel);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
    }

    private static async Task SeedItemAsync(RunningHost running, Guid libraryId, Guid rootId)
    {
        await using var scope = running.App.Services.CreateAsyncScope();
        var item = MediaItem.Create(
            Guid.CreateVersion7(), libraryId, ItemKind.Movie, $"Film {Guid.CreateVersion7():N}", new DateTimeOffset(2026, 10, 16, 9, 0, 0, TimeSpan.Zero), rootId: rootId, path: $"film-{Guid.CreateVersion7():N}.mkv").Value;
        (await scope.ServiceProvider.GetRequiredService<IMediaItemRepository>().AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
    }

    private string NewFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "stratos-tests", Guid.CreateVersion7().ToString("N"));
        Directory.CreateDirectory(folder);
        _folders.Add(folder);
        return folder;
    }

    private static async Task<TokenResponse> SignInGuestAsync(RunningHost running)
    {
        var login = new SignInRequest(GuestEmail, GuestPassword, new DeviceInfoDto(Guid.CreateVersion7(), "Phone", "SMP", "1.0"));
        using var response = await SendAsync(running, null, HttpMethod.Post, "/api/v1/auth/sign-in", login);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
    }

    private static async Task<T> GetAsync<T>(RunningHost running, TokenResponse token, string url)
    {
        using var response = await SendAsync(running, token, HttpMethod.Get, url);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<T>(StratosJson.Options, Cancel))!;
    }

    // Sends with an explicit token (or none), never with the admin token set on the shared client.
    private static async Task<HttpResponseMessage> SendAsync(RunningHost running, TokenResponse? token, HttpMethod method, string url, object? body = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType(), options: StratosJson.Options);
        }

        request.Headers.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token.AccessToken);
        using var client = running.NewClient();
        return await client.SendAsync(request, Cancel);
    }
}
