// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Events;
using Stratos.Core.Items;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Realtime;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Items;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Progress;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Realtime;

/// <summary>Tests the SignalR hub at <c>/hubs/stratos</c> with a real client over a real socket.</summary>
public sealed class StratosHubTests
{
    // Generous: under a full parallel run on a loaded 4-core machine a message took more than 10 s (2026-10-16).
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    /// <summary>Verifies that a connection without a token is refused at negotiate with 401, and one whose token has no profile with 403.</summary>
    [Fact]
    public async Task Connect_NoTokenOrNoProfile_IsRefused()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        var issuer = running.App.Services.GetRequiredService<IAccessTokenIssuer>();
        var withoutProfile = issuer.Issue(new AccessTokenRequest(Guid.CreateVersion7(), null, UserRole.Viewer, Guid.CreateVersion7())).Token;
        await using var anonymous = CreateConnection(running, null);
        await using var profileless = CreateConnection(running, withoutProfile);
        await using var garbage = CreateConnection(running, "not-a-token");

        // Act
        var first = await Assert.ThrowsAsync<HttpRequestException>(() => anonymous.StartAsync(TestContext.Current.CancellationToken));
        var second = await Assert.ThrowsAsync<HttpRequestException>(() => profileless.StartAsync(TestContext.Current.CancellationToken));
        var third = await Assert.ThrowsAsync<HttpRequestException>(() => garbage.StartAsync(TestContext.Current.CancellationToken));

        // Assert
        first.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        second.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        third.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Verifies that the <c>access_token</c> query parameter is accepted for the hub and for nothing else.</summary>
    [Fact]
    public async Task QueryToken_OutsideTheHub_IsNotAccepted()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        running.AuthorizeAsServerAdmin();
        var token = Token(running);
        running.Client.DefaultRequestHeaders.Authorization = null;

        // Act
        using var api = await running.Client.GetAsync($"/api/v1/libraries?access_token={token}", TestContext.Current.CancellationToken);

        // Assert
        api.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Verifies the groups: a profile with access to a library gets its scan progress, a profile without access gets
    /// nothing about it (not even that it exists), and an admin gets the progress of every library.
    /// </summary>
    [Fact]
    public async Task ScanProgress_LibraryAccess_GoesOnlyToProfilesThatMaySeeTheLibrary()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        await running.SignInAsAdminAsync(TestContext.Current.CancellationToken);
        var visible = await CreateLibraryAsync(running, "Filmovi");
        var hidden = await CreateLibraryAsync(running, "Skriveno");
        var friend = await CreateGuestAsync(running, "prijatelj@example.test", [visible.Id]);
        var stranger = await CreateGuestAsync(running, "stranac@example.test", []);
        var adminToken = Token(running);
        var seenByFriend = new ConcurrentQueue<ScanProgressDto>();
        var seenByStranger = new ConcurrentQueue<ScanProgressDto>();
        var seenByAdmin = new ConcurrentQueue<ScanProgressDto>();
        await using var friendConnection = CreateConnection(running, friend);
        await using var strangerConnection = CreateConnection(running, stranger);
        await using var adminConnection = CreateConnection(running, adminToken);
        friendConnection.On<ScanProgressDto>(nameof(IStratosClient.LibraryScanProgress), seenByFriend.Enqueue);
        strangerConnection.On<ScanProgressDto>(nameof(IStratosClient.LibraryScanProgress), seenByStranger.Enqueue);
        adminConnection.On<ScanProgressDto>(nameof(IStratosClient.LibraryScanProgress), seenByAdmin.Enqueue);
        await StartAndSettleAsync(friendConnection);
        await StartAndSettleAsync(strangerConnection);
        await StartAndSettleAsync(adminConnection);
        await using var scope = running.App.Services.CreateAsyncScope();
        var events = scope.ServiceProvider.GetRequiredService<IEventPublisher>();
        var now = new DateTimeOffset(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);

        // Act: the hidden library first, so that the visible one arriving proves the hidden one had its chance.
        await events.PublishAsync(new LibraryScanProgressed(hidden.Id, ScanPhase.Discovering, 1, 10, now), TestContext.Current.CancellationToken);
        await events.PublishAsync(new LibraryScanProgressed(visible.Id, ScanPhase.Discovering, 2, 10, now), TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => !seenByFriend.IsEmpty && seenByAdmin.Count >= 2);
        await Task.Delay(300, TestContext.Current.CancellationToken);

        // Assert
        seenByFriend.Select(progress => progress.LibraryId).Should().Equal(visible.Id);
        seenByStranger.Should().BeEmpty();
        seenByAdmin.Select(progress => progress.LibraryId).Should().Equal(hidden.Id, visible.Id);
    }

    /// <summary>
    /// Verifies the item events (GAPS #55): an added item reaches the profile that may see the library and the admin as one
    /// <c>ItemAdded</c> with its summary (an update right after is folded into it), a removal reaches them as
    /// <c>ItemRemoved</c>, and a profile without access to the library gets nothing.
    /// </summary>
    [Fact]
    public async Task ItemEvents_LibraryAccess_GoOnlyToProfilesThatMaySeeTheLibrary()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        await running.SignInAsAdminAsync(TestContext.Current.CancellationToken);
        var library = await CreateLibraryAsync(running, "Filmovi");
        var friend = await CreateGuestAsync(running, "prijatelj@example.test", [library.Id]);
        var stranger = await CreateGuestAsync(running, "stranac@example.test", []);
        var adminToken = Token(running);
        var added = new ConcurrentQueue<MediaItemSummaryDto>();
        var updated = new ConcurrentQueue<MediaItemSummaryDto>();
        var removed = new ConcurrentQueue<Guid>();
        var seenByStranger = new ConcurrentQueue<string>();
        var seenByAdmin = new ConcurrentQueue<Guid>();
        await using var friendConnection = CreateConnection(running, friend);
        await using var strangerConnection = CreateConnection(running, stranger);
        await using var adminConnection = CreateConnection(running, adminToken);
        friendConnection.On<MediaItemSummaryDto>(nameof(IStratosClient.ItemAdded), added.Enqueue);
        friendConnection.On<MediaItemSummaryDto>(nameof(IStratosClient.ItemUpdated), updated.Enqueue);
        friendConnection.On<Guid>(nameof(IStratosClient.ItemRemoved), removed.Enqueue);
        adminConnection.On<Guid>(nameof(IStratosClient.ItemRemoved), seenByAdmin.Enqueue);
        strangerConnection.On<MediaItemSummaryDto>(nameof(IStratosClient.ItemAdded), _ => seenByStranger.Enqueue("added"));
        strangerConnection.On<MediaItemSummaryDto>(nameof(IStratosClient.ItemUpdated), _ => seenByStranger.Enqueue("updated"));
        strangerConnection.On<Guid>(nameof(IStratosClient.ItemRemoved), _ => seenByStranger.Enqueue("removed"));
        await StartAndSettleAsync(friendConnection);
        await StartAndSettleAsync(strangerConnection);
        await StartAndSettleAsync(adminConnection);
        await using var scope = running.App.Services.CreateAsyncScope();
        var events = scope.ServiceProvider.GetRequiredService<IEventPublisher>();
        var now = new DateTimeOffset(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);
        var rootId = library.Roots is { Count: > 0 } roots ? roots[0].Id : null;
        var item = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Movie, "Casablanca", now, rootId: rootId, path: "Casablanca.mkv", durationMs: 6_000_000).Value;
        (await scope.ServiceProvider.GetRequiredService<IMediaItemRepository>().AddAsync(item, TestContext.Current.CancellationToken)).IsSuccess.Should().BeTrue();
        var gone = Guid.CreateVersion7();

        // Act
        await events.PublishAsync(new ItemAdded(item.Id, library.Id, ItemKind.Movie, now), TestContext.Current.CancellationToken);
        await events.PublishAsync(new ItemUpdated(item.Id, library.Id, ItemKind.Movie, now), TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => !added.IsEmpty);
        await events.PublishAsync(new ItemRemoved(gone, library.Id, ItemKind.Movie, now), TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => !removed.IsEmpty && !seenByAdmin.IsEmpty);
        await Task.Delay(1200, TestContext.Current.CancellationToken);

        // Assert
        added.Should().ContainSingle().Which.Should().Match<MediaItemSummaryDto>(summary => summary.Id == item.Id && summary.Title == "Casablanca");
        updated.Should().BeEmpty("an update in the same batch as the add is folded into it");
        removed.Should().Equal(gone);
        seenByAdmin.Should().Equal(gone);
        seenByStranger.Should().BeEmpty();
    }

    /// <summary>
    /// Verifies that a server admin gets the item events of its own home videos (SEC-R5, I1), which go only to the library's
    /// group, and gets each event of a shared library once, although it is in both the library's group and the admin group.
    /// </summary>
    [Fact]
    public async Task ItemEvents_ServerAdmin_GetsItsHomeVideosAndEachEventOnce()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        await running.SignInAsAdminAsync(TestContext.Current.CancellationToken);
        var homeVideos = await CreateLibraryAsync(running, "Kućni videi", LibraryContent.HomeVideos);
        var shared = await CreateLibraryAsync(running, "Filmovi");
        var seenByAdmin = new ConcurrentQueue<Guid>();
        await using var adminConnection = CreateConnection(running, Token(running));
        adminConnection.On<Guid>(nameof(IStratosClient.ItemRemoved), seenByAdmin.Enqueue);
        await StartAndSettleAsync(adminConnection);
        await using var scope = running.App.Services.CreateAsyncScope();
        var events = scope.ServiceProvider.GetRequiredService<IEventPublisher>();
        var now = new DateTimeOffset(2026, 10, 19, 12, 0, 0, TimeSpan.Zero);
        var homeVideo = Guid.CreateVersion7();
        var film = Guid.CreateVersion7();

        // Act
        await events.PublishAsync(new ItemRemoved(homeVideo, homeVideos.Id, ItemKind.Movie, now), TestContext.Current.CancellationToken);
        await events.PublishAsync(new ItemRemoved(film, shared.Id, ItemKind.Movie, now), TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => seenByAdmin.Count >= 2);
        await Task.Delay(1200, TestContext.Current.CancellationToken);

        // Assert
        seenByAdmin.Should().BeEquivalentTo([homeVideo, film]);
    }

    /// <summary>Verifies that <c>LibraryRootOffline</c> reaches server admins and nobody else, also for a library the other profile may see.</summary>
    [Fact]
    public async Task RootOffline_NonAdminFriend_GoesOnlyToServerAdmins()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        await running.SignInAsAdminAsync(TestContext.Current.CancellationToken);
        var library = await CreateLibraryAsync(running, "Filmovi");
        var friend = await CreateGuestAsync(running, "prijatelj@example.test", [library.Id]);
        var adminToken = Token(running);
        var adminReceived = new TaskCompletionSource<RootOfflineDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        var friendSaw = new ConcurrentQueue<RootOfflineDto>();
        await using var adminConnection = CreateConnection(running, adminToken);
        await using var friendConnection = CreateConnection(running, friend);
        adminConnection.On<RootOfflineDto>(nameof(IStratosClient.LibraryRootOffline), adminReceived.SetResult);
        friendConnection.On<RootOfflineDto>(nameof(IStratosClient.LibraryRootOffline), friendSaw.Enqueue);
        await StartAndSettleAsync(adminConnection);
        await StartAndSettleAsync(friendConnection);
        await using var scope = running.App.Services.CreateAsyncScope();
        var events = scope.ServiceProvider.GetRequiredService<IEventPublisher>();
        var rootId = Guid.CreateVersion7();
        var when = new DateTimeOffset(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);

        // Act
        await events.PublishAsync(new LibraryRootOffline(library.Id, rootId, "/mnt/filmovi", HeldBack: true, 40, 50, when), TestContext.Current.CancellationToken);
        var alert = await adminReceived.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        await Task.Delay(300, TestContext.Current.CancellationToken);

        // Assert
        alert.Should().Be(new RootOfflineDto(library.Id, rootId, "/mnt/filmovi", true, 40, 50, when));
        friendSaw.Should().BeEmpty();
    }

    /// <summary>
    /// Verifies ADMNET-01g.2: administration events reach a server admin connected from the home network, not the same admin
    /// connected from outside it, who still gets the library events.
    /// </summary>
    [Fact]
    public async Task RootOffline_AdminFromOutside_GetsLibraryEventsButNoAdminEvents()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        await running.SignInAsAdminAsync(TestContext.Current.CancellationToken);
        var library = await CreateLibraryAsync(running, "Filmovi");
        var adminToken = Token(running);
        var homeReceived = new TaskCompletionSource<RootOfflineDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        var outsideRemoved = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        var outsideSaw = new ConcurrentQueue<RootOfflineDto>();
        await using var home = CreateConnection(running, adminToken);
        await using var outside = CreateConnection(running, adminToken, forwardedFor: "203.0.113.7");
        home.On<RootOfflineDto>(nameof(IStratosClient.LibraryRootOffline), homeReceived.SetResult);
        outside.On<RootOfflineDto>(nameof(IStratosClient.LibraryRootOffline), outsideSaw.Enqueue);
        outside.On<Guid>(nameof(IStratosClient.ItemRemoved), outsideRemoved.SetResult);
        await StartAndSettleAsync(home);
        await StartAndSettleAsync(outside);
        await using var scope = running.App.Services.CreateAsyncScope();
        var events = scope.ServiceProvider.GetRequiredService<IEventPublisher>();
        var itemId = Guid.CreateVersion7();

        // Act
        await events.PublishAsync(new LibraryRootOffline(library.Id, Guid.CreateVersion7(), "/mnt/filmovi", HeldBack: true, 40, 50, DateTimeOffset.UnixEpoch), TestContext.Current.CancellationToken);
        await homeReceived.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        await Hub(running).Clients.Groups(HubGroups.ForLibraryEvent(library.Id)).ItemRemoved(itemId);
        var removed = await outsideRemoved.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        await Task.Delay(300, TestContext.Current.CancellationToken);

        // Assert
        removed.Should().Be(itemId);
        outsideSaw.Should().BeEmpty();
    }

    /// <summary>Verifies that a connected client receives a broadcast DTO, serialized with the SDK's conventions.</summary>
    [Fact]
    public async Task Broadcast_LibraryScanProgress_ReachesAConnectedClient()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        // An admin's connection reads the home-video libraries it may see, so the database must exist.
        await StratosHost.MigrateAsync(running.App, TestContext.Current.CancellationToken);
        running.AuthorizeAsServerAdmin();
        await using var connection = CreateConnection(running, Token(running));
        var received = new TaskCompletionSource<ScanProgressDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<ScanProgressDto>(nameof(IStratosClient.LibraryScanProgress), received.SetResult);
        await StartAndSettleAsync(connection);
        var sent = new ScanProgressDto(Guid.CreateVersion7(), ScanPhase.FetchingMetadata, 12, 40);

        // Act
        await Hub(running).Clients.All.LibraryScanProgress(sent);

        // Assert
        var result = await received.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        result.Should().Be(sent);
    }

    /// <summary>Verifies that every client that is connected gets the event, and only the ones that are connected.</summary>
    [Fact]
    public async Task Broadcast_ItemRemoved_ReachesEveryConnectedClient()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        // An admin's connection reads the home-video libraries it may see, so the database must exist.
        await StratosHost.MigrateAsync(running.App, TestContext.Current.CancellationToken);
        running.AuthorizeAsServerAdmin();
        await using var first = CreateConnection(running, Token(running));
        await using var second = CreateConnection(running, Token(running));
        var firstReceived = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondReceived = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        first.On<Guid>(nameof(IStratosClient.ItemRemoved), firstReceived.SetResult);
        second.On<Guid>(nameof(IStratosClient.ItemRemoved), secondReceived.SetResult);
        await StartAndSettleAsync(first);
        await StartAndSettleAsync(second);
        var itemId = Guid.CreateVersion7();

        // Act
        await Hub(running).Clients.All.ItemRemoved(itemId);

        // Assert
        (await firstReceived.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken)).Should().Be(itemId);
        (await secondReceived.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken)).Should().Be(itemId);
    }

    /// <summary>Verifies that the positional arguments of a playback sync arrive in order.</summary>
    [Fact]
    public async Task Broadcast_PlaybackSync_DeliversTheArgumentsInOrder()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        // An admin's connection reads the home-video libraries it may see, so the database must exist.
        await StratosHost.MigrateAsync(running.App, TestContext.Current.CancellationToken);
        running.AuthorizeAsServerAdmin();
        await using var connection = CreateConnection(running, Token(running));
        var received = new TaskCompletionSource<(Guid, long, bool)>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<Guid, long, bool>(nameof(IStratosClient.PlaybackSync), (id, position, paused) => received.SetResult((id, position, paused)));
        await StartAndSettleAsync(connection);
        var itemId = Guid.CreateVersion7();

        // Act
        await Hub(running).Clients.All.PlaybackSync(itemId, 93_500, isPaused: true);

        // Assert
        (await received.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken)).Should().Be((itemId, 93_500L, true));
    }

    /// <summary>Verifies that a guest's open connection ends when the admin removes a library from the guest's access (GAPS #66).</summary>
    [Fact]
    public async Task AccessChange_LibraryRemovedFromGuest_EndsTheOpenConnection()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
        await StratosHost.MigrateAsync(running.App, TestContext.Current.CancellationToken);
        running.AuthorizeAsServerAdmin();
        var library = await CreateLibraryAsync(running, "Filmovi");
        var (token, accountId) = await CreateGuestWithIdAsync(running, "gost-66@example.test", [library.Id]);
        await using var guest = CreateConnection(running, token);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        guest.Closed += _ =>
        {
            closed.TrySetResult();
            return Task.CompletedTask;
        };
        await StartAndSettleAsync(guest);

        // Act
        using var change = await running.Client.PutAsJsonAsync(
            $"/api/v1/accounts/{accountId}/libraries",
            new SetLibraryAccessRequest(false, []),
            StratosJson.Options,
            TestContext.Current.CancellationToken);
        change.EnsureSuccessStatusCode();

        // Assert
        await closed.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        guest.State.Should().Be(HubConnectionState.Disconnected);
    }

    // StartAsync returns before the server's OnConnectedAsync has joined the groups, and an event published in that gap
    // misses the connection (GAPS #53). The server handles a connection's messages only after OnConnectedAsync, so a
    // call that comes back, even refused, proves the groups are joined.
    private static async Task StartAndSettleAsync(HubConnection connection)
    {
        await connection.StartAsync(TestContext.Current.CancellationToken);
        var unknownItem = new ProgressReport(Guid.CreateVersion7(), 0);
        await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync(nameof(StratosHub.ReportProgress), unknownItem, TestContext.Current.CancellationToken));
    }

    private static string Token(RunningHost running) => running.Client.DefaultRequestHeaders.Authorization!.Parameter!;

    private static IHubContext<StratosHub, IStratosClient> Hub(RunningHost running) =>
        running.App.Services.GetRequiredService<IHubContext<StratosHub, IStratosClient>>();

    // A forwarding header that no trusted proxy sent makes the connection a caller from outside the home network.
    private static HubConnection CreateConnection(RunningHost running, string? accessToken, string? forwardedFor = null) =>
        new HubConnectionBuilder()
            .WithUrl(new Uri(running.Client.BaseAddress!, StratosHub.Path), options =>
            {
                options.AccessTokenProvider = () => Task.FromResult(accessToken);
                if (forwardedFor is not null)
                {
                    options.Headers["X-Forwarded-For"] = forwardedFor;
                }
            })
            .AddJsonProtocol(options => StratosJson.Apply(options.PayloadSerializerOptions))
            .Build();

    private static async Task<LibraryDto> CreateLibraryAsync(RunningHost running, string name, LibraryContent content = LibraryContent.Films)
    {
        var folder = Directory.CreateTempSubdirectory("stratos-hub-").FullName;
        using var created = await running.Client.PostAsJsonAsync(
            "/api/v1/libraries",
            new CreateLibraryRequest(name, MediaType.Video, [new LibraryRootDto(StorageKind.Local, folder)], content),
            StratosJson.Options,
            TestContext.Current.CancellationToken);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, TestContext.Current.CancellationToken))!;
    }

    /// <summary>Makes a one-profile account that sees only <paramref name="libraryIds"/> and returns its access token.</summary>
    private static async Task<string> CreateGuestAsync(RunningHost running, string email, IReadOnlyList<Guid> libraryIds) =>
        (await CreateGuestWithIdAsync(running, email, libraryIds)).Token;

    private static async Task<(string Token, Guid AccountId)> CreateGuestWithIdAsync(RunningHost running, string email, IReadOnlyList<Guid> libraryIds)
    {
        const string password = "Zelena-Jabuka-2026!";
        var cancel = TestContext.Current.CancellationToken;
        using var created = await running.Client.PostAsJsonAsync("/api/v1/accounts", new CreateAccountRequest(email, password, "Gost"), StratosJson.Options, cancel);
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<AccountDto>(StratosJson.Options, cancel))!.Id;
        using var access = await running.Client.PutAsJsonAsync($"/api/v1/accounts/{id}/libraries", new SetLibraryAccessRequest(false, libraryIds), StratosJson.Options, cancel);
        access.EnsureSuccessStatusCode();
        using var anonymous = running.NewClient();
        var login = new SignInRequest(email, password, new DeviceInfoDto(Guid.CreateVersion7(), "Phone", "SMP", "1.0"));
        using var signedIn = await anonymous.PostAsJsonAsync("/api/v1/auth/sign-in", login, StratosJson.Options, cancel);
        signedIn.EnsureSuccessStatusCode();
        var tokens = (await signedIn.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, cancel))!;
        tokens.ProfileId.Should().NotBeNull("an account with one profile signs in with it");
        return (tokens.AccessToken, id);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(Timeout);
        while (!condition())
        {
            await Task.Delay(25, timeout.Token);
        }
    }
}
