// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Scanning;
using Stratos.Core.Storage;
using Stratos.Core.Streaming;
using Stratos.MediaServer.Tests.Auth;
using Stratos.MediaServer.Tests.Identity;
using Stratos.MediaServer.Tests.MediaInputs;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Serialization;
using Stratos.Storage.Local;

namespace Stratos.MediaServer.Tests.Streaming;

/// <summary>
/// A started host for the direct-play tests: a scanned local library with one film, a library on a non-local root
/// (<see cref="RemoteStorageProvider"/>, which claims SMB) with another, the admin signed in, and a clock the test moves.
/// </summary>
internal sealed class StreamWorld : IAsyncDisposable
{
    /// <summary>The size of each test file.</summary>
    public const int FileSize = 64 * 1024;

    /// <summary>The e-mail address of the guest account <see cref="GuestAsync"/> creates.</summary>
    public const string GuestEmail = "guest@example.test";

    /// <summary>The password of the guest account.</summary>
    public const string GuestPassword = "Plava-Kruska-2026!";

    private readonly TestHost _host;
    private readonly string _folder;

    private StreamWorld(TestHost host, string folder)
    {
        _host = host;
        _folder = folder;
    }

    /// <summary>Gets the running host.</summary>
    public RunningHost Running { get; private set; } = null!;

    /// <summary>Gets a client with the admin's access token.</summary>
    public HttpClient Client => Running.Client;

    /// <summary>Gets the host's services.</summary>
    public IServiceProvider Services => Running.App.Services;

    /// <summary>Gets the host's clock.</summary>
    public ManualTimeProvider Clock { get; } = new(TimeProvider.System.GetUtcNow());

    /// <summary>Gets the non-local storage provider.</summary>
    public RemoteStorageProvider Remote { get; } = new();

    /// <summary>Gets the admin's access token.</summary>
    public string AccessToken { get; private set; } = string.Empty;

    /// <summary>Gets the film on the local root.</summary>
    public MediaItem LocalFilm { get; private set; } = null!;

    /// <summary>Gets the film on the non-local root.</summary>
    public MediaItem RemoteFilm { get; private set; } = null!;

    /// <summary>Gets the library on the local root.</summary>
    public Library LocalLibrary { get; private set; } = null!;

    /// <summary>Gets the content of the local film.</summary>
    public byte[] LocalContent { get; } = Pattern(7);

    /// <summary>Gets the content of the non-local film.</summary>
    public byte[] RemoteContent { get; } = Pattern(13);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Starts the host and builds the libraries.</summary>
    /// <param name="folder">An empty temporary folder for the local library; the caller deletes it.</param>
    /// <param name="logs">A log provider to add to the host, if any.</param>
    /// <param name="extraArgs">Further command-line arguments for the host.</param>
    /// <returns>The world.</returns>
    public static async Task<StreamWorld> StartAsync(string folder, ILoggerProvider? logs = null, params string[] extraArgs)
    {
        var host = TestHost.Create(extraArgs);
        var world = new StreamWorld(host, folder);
        host.Builder.Services.AddSingleton<TimeProvider>(world.Clock);
        host.Builder.Services.RemoveAll<IStorageProvider>();
        host.Builder.Services.AddSingleton<IStorageProvider, LocalStorageProvider>();
        host.Builder.Services.AddSingleton<IStorageProvider>(world.Remote);
        if (logs is not null)
        {
            host.Builder.Logging.AddProvider(logs);
        }

        world.Running = await host.StartAsync(cancellationToken: Cancel);
        world.AccessToken = (await world.Running.SignInAsAdminAsync(Cancel)).AccessToken;
        await world.BuildLibrariesAsync();
        return world;
    }

    /// <summary>Reads a claim of the admin's access token.</summary>
    /// <param name="name">The claim (<c>sid</c>, <c>profile</c>).</param>
    /// <returns>Its value as an ID.</returns>
    public Guid Claim(string name) => Claim(AccessToken, name);

    /// <summary>Reads a claim of an access token.</summary>
    /// <param name="accessToken">The access token.</param>
    /// <param name="name">The claim.</param>
    /// <returns>Its value as an ID.</returns>
    public static Guid Claim(string accessToken, string name) => Guid.Parse(new JsonWebToken(accessToken).GetClaim(name).Value);

    /// <summary>Issues a stream token for the admin's sign-in and profile.</summary>
    /// <param name="itemId">The item.</param>
    /// <returns>The token.</returns>
    public Task<string> IssueAsync(Guid itemId) => IssueAsync(itemId, AccessToken);

    /// <summary>Issues a stream token for the sign-in and profile of an access token.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="accessToken">The access token.</param>
    /// <returns>The token.</returns>
    public async Task<string> IssueAsync(Guid itemId, string accessToken)
    {
        var issued = await Services.GetRequiredService<IStreamTokens>().IssueAsync(itemId, Claim(accessToken, "profile"), Claim(accessToken, "sid"), null, Cancel);
        issued.IsSuccess.Should().BeTrue();
        return issued.Value.Token;
    }

    /// <summary>Creates an account that may see no library, signs it in, and returns its access token.</summary>
    /// <returns>The guest's access token.</returns>
    public async Task<string> GuestAsync()
    {
        await using (var scope = Services.CreateAsyncScope())
        {
            var created = await scope.ServiceProvider.GetRequiredService<CreateAccountHandler>().HandleAsync(new CreateAccountRequest(GuestEmail, GuestPassword, "Gost"), Cancel);
            created.IsSuccess.Should().BeTrue();
        }

        var login = new SignInRequest(GuestEmail, GuestPassword, new DeviceInfoDto(Guid.CreateVersion7(), "Phone", "SMP", "1.0"));
        using var response = await Anonymous().PostAsJsonAsync("/api/v1/auth/sign-in", login, StratosJson.Options, Cancel);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!.AccessToken;
    }

    /// <summary>Creates a client without credentials.</summary>
    /// <returns>The client.</returns>
    public HttpClient Anonymous() => new() { BaseAddress = Client.BaseAddress };

    /// <summary>Creates a client with an access token.</summary>
    /// <param name="accessToken">The access token.</param>
    /// <returns>The client.</returns>
    public HttpClient WithToken(string accessToken)
    {
        var client = Anonymous();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    /// <summary>Adds an item for a file that exists only for this test (not scanned), in the local library.</summary>
    /// <param name="title">The title.</param>
    /// <param name="path">The path below the local root.</param>
    /// <returns>The item.</returns>
    public async Task<MediaItem> AddLocalItemAsync(string title, string path)
    {
        var item = MediaItem.Create(Guid.CreateVersion7(), LocalLibrary.Id, ItemKind.Movie, title, Clock.GetUtcNow(), rootId: LocalLibrary.Roots[0].Id, path: path).Value;
        (await Services.GetRequiredService<IMediaItemRepository>().AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        return item;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await Running.DisposeAsync();
        _host.Dispose();
    }

    /// <summary>Makes a file whose every byte says where it is, so a wrong offset shows.</summary>
    private static byte[] Pattern(int seed)
    {
        var bytes = new byte[FileSize];
        for (var index = 0; index < bytes.Length; index++)
        {
            bytes[index] = (byte)((index * seed) + (index >> 8));
        }

        return bytes;
    }

    private async Task BuildLibrariesAsync()
    {
        var film = Path.Combine(_folder, "Alpha (2001)", "Alpha (2001).mkv");
        Directory.CreateDirectory(Path.GetDirectoryName(film)!);
        await File.WriteAllBytesAsync(film, LocalContent, Cancel);

        using var created = await Client.PostAsJsonAsync(
            "/api/v1/libraries",
            new CreateLibraryRequest("Local", MediaType.Video, [new LibraryRootDto(StorageKind.Local, _folder)], Stratos.Sdk.Libraries.LibraryContent.Films),
            StratosJson.Options,
            Cancel);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var libraryId = (await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!.Id;

        await using var scope = Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<LibraryScanService>().ScanAsync(new ScanRequest(libraryId), Cancel)).IsSuccess.Should().BeTrue();
        var libraries = scope.ServiceProvider.GetRequiredService<ILibraryRepository>();
        var items = scope.ServiceProvider.GetRequiredService<IMediaItemRepository>();
        LocalLibrary = (await libraries.GetByIdAsync(libraryId, Cancel))!;
        LocalFilm = (await items.GetByPathAsync(LocalLibrary.Roots[0].Id, "Alpha (2001)/Alpha (2001).mkv", Cancel))!;
        LocalFilm.Should().NotBeNull();

        // The non-local library is written directly: the test provider cannot list, so it is not scanned.
        var root = LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Smb, RemoteStorageProvider.Root.Location).Value;
        var remote = Library.Create(Guid.CreateVersion7(), "NAS", MediaType.Video, [root], LocalLibrary.PluginId, Clock.GetUtcNow(), content: LibraryContent.Films).Value;
        (await libraries.AddAsync(remote, Cancel)).IsSuccess.Should().BeTrue();
        Remote.Add("Beta (2002)/Beta (2002).mp4", RemoteContent);
        RemoteFilm = MediaItem.Create(Guid.CreateVersion7(), remote.Id, ItemKind.Movie, "Beta", Clock.GetUtcNow(), rootId: root.Id, path: "Beta (2002)/Beta (2002).mp4", durationMs: 5_400_000).Value;
        (await items.AddAsync(RemoteFilm, Cancel)).IsSuccess.Should().BeTrue();
    }
}
