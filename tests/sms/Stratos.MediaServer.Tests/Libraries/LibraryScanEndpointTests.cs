// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Stratos.MediaServer.Realtime;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Errors;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Plugins;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Libraries;

/// <summary>
/// <c>POST</c> and <c>GET /api/v1/libraries/{id}/scan</c> and the progress events (LIB-03.4, LIB-03.5) in the real host.
/// A test plugin stands in for the Video plugin; it can hold a scan in the resolve step until the test lets it go.
/// </summary>
public sealed class LibraryScanEndpointTests : IDisposable
{
    private const string GuestEmail = "guest@example.test";
    private const string GuestPassword = "Plava-Kruska-2027?";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-scan-endpoint-{Guid.NewGuid():N}");
    private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Creates the folder the library reads, with two files.</summary>
    public LibraryScanEndpointTests()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "Arrival (2016).mkv"), "not really a video");
        File.WriteAllText(Path.Combine(_folder, "Dune (2021).mkv"), "not really a video");
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        _gate.TrySetResult();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies that a scan answers 202 at once, runs in the background, and leaves its summary in the status.</summary>
    [Fact]
    public async Task Scan_AsAdmin_AnswersAcceptedAndFinishesInTheBackground()
    {
        // Arrange
        _gate.SetResult();
        using var host = TestHost.Create([new GatedPlugin(_gate)]);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var library = await CreateLibraryAsync(running);

        // Act
        using var response = await running.Client.PostAsync($"/api/v1/libraries/{library.Id}/scan", null, Cancel);
        var status = await WaitUntilIdleAsync(running, library.Id);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        status.LastError.Should().BeNull();
        status.LastSummary!.Added.Should().Be(2);
        status.LastFinishedAt.Should().NotBeNull();
    }

    /// <summary>Verifies that a second request while a scan runs is a 409 <c>scan.alreadyRunning</c>, and that the library can be scanned again afterwards.</summary>
    [Fact]
    public async Task Scan_WhileOneRuns_AnswersConflictUntilItEnds()
    {
        // Arrange
        using var host = TestHost.Create([new GatedPlugin(_gate)]);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var library = await CreateLibraryAsync(running);
        using var first = await running.Client.PostAsJsonAsync($"/api/v1/libraries/{library.Id}/scan", new StartScanRequest(LibraryScanMode.Full), StratosJson.Options, Cancel);

        // Act
        using var second = await running.Client.PostAsync($"/api/v1/libraries/{library.Id}/scan", null, Cancel);
        var during = await running.Client.GetFromJsonAsync<ScanStatusDto>($"/api/v1/libraries/{library.Id}/scan", StratosJson.Options, Cancel);
        var problem = await second.Content.ReadFromJsonAsync<ProblemDetailsDto>(StratosJson.Options, Cancel);
        _gate.SetResult();
        await WaitUntilIdleAsync(running, library.Id);
        using var third = await running.Client.PostAsync($"/api/v1/libraries/{library.Id}/scan", null, Cancel);
        await WaitUntilIdleAsync(running, library.Id);

        // Assert
        first.StatusCode.Should().Be(HttpStatusCode.Accepted);
        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
        problem!.Type.Should().EndWith("conflict");
        (await second.Content.ReadAsStringAsync(Cancel)).Should().Contain("scan.alreadyRunning");
        during!.IsRunning.Should().BeTrue();
        third.StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    /// <summary>Verifies that an unknown library is a 404 for both the start and the status, and nothing starts.</summary>
    [Fact]
    public async Task Scan_UnknownLibrary_AnswersNotFound()
    {
        // Arrange
        using var host = TestHost.Create([new GatedPlugin(_gate)]);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var id = Guid.CreateVersion7();

        // Act
        using var post = await running.Client.PostAsync($"/api/v1/libraries/{id}/scan", null, Cancel);
        using var get = await running.Client.GetAsync($"/api/v1/libraries/{id}/scan", Cancel);

        // Assert
        post.StatusCode.Should().Be(HttpStatusCode.NotFound);
        get.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies that only server admins scan: a guest gets 403 and a request without a token 401.</summary>
    [Fact]
    public async Task Scan_NotServerAdmin_IsRefused()
    {
        // Arrange
        _gate.SetResult();
        using var host = TestHost.Create([new GatedPlugin(_gate)]);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var library = await CreateLibraryAsync(running);
        (await running.Client.PostAsJsonAsync("/api/v1/accounts", new CreateAccountRequest(GuestEmail, GuestPassword, "Gost"), StratosJson.Options, Cancel)).EnsureSuccessStatusCode();
        var login = new SignInRequest(GuestEmail, GuestPassword, new DeviceInfoDto(Guid.CreateVersion7(), "Phone", "SMP", "1.0"));
        using var signedIn = await running.NewClient().PostAsJsonAsync("/api/v1/auth/sign-in", login, StratosJson.Options, Cancel);
        var guest = (await signedIn.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;

        // Act
        using var post = await SendAsync(running, guest, HttpMethod.Post, $"/api/v1/libraries/{library.Id}/scan");
        using var get = await SendAsync(running, guest, HttpMethod.Get, $"/api/v1/libraries/{library.Id}/scan");
        using var anonymous = await SendAsync(running, null, HttpMethod.Post, $"/api/v1/libraries/{library.Id}/scan");

        // Assert
        post.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        get.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await running.Client.GetFromJsonAsync<ScanStatusDto>($"/api/v1/libraries/{library.Id}/scan", StratosJson.Options, Cancel))!.IsRunning.Should().BeFalse();
    }

    /// <summary>Verifies that a connected hub client receives <c>LibraryScanProgress</c> up to <c>completed</c> for the scanned library.</summary>
    [Fact]
    public async Task Scan_HubClientConnected_ReceivesProgressUntilCompleted()
    {
        // Arrange
        _gate.SetResult();
        using var host = TestHost.Create([new GatedPlugin(_gate)]);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var library = await CreateLibraryAsync(running);
        await using var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(running.Client.BaseAddress!, StratosHub.Path), options => options.AccessTokenProvider = () => Task.FromResult<string?>(running.Client.DefaultRequestHeaders.Authorization!.Parameter))
            .AddJsonProtocol(options => StratosJson.Apply(options.PayloadSerializerOptions))
            .Build();
        var phases = new List<ScanProgressDto>();
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<ScanProgressDto>(nameof(IStratosClient.LibraryScanProgress), progress =>
        {
            lock (phases)
            {
                phases.Add(progress);
            }

            if (progress.Phase == ScanPhase.Completed)
            {
                completed.TrySetResult();
            }
        });
        await connection.StartAsync(Cancel);

        // Act
        using var response = await running.Client.PostAsync($"/api/v1/libraries/{library.Id}/scan", null, Cancel);
        await completed.Task.WaitAsync(Timeout, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        lock (phases)
        {
            phases.Should().OnlyContain(progress => progress.LibraryId == library.Id);
            phases.Select(progress => progress.Phase).Should().StartWith(ScanPhase.Discovering).And.EndWith(ScanPhase.Completed);
            phases[^1].Scanned.Should().Be(2);
        }
    }

    /// <summary>Verifies that a scan of a library whose folder is gone reports the root offline in its summary, and the single-flight lock is released.</summary>
    [Fact]
    public async Task Scan_RootGone_ReportsItOfflineAndReleasesTheLock()
    {
        // Arrange
        _gate.SetResult();
        using var host = TestHost.Create([new GatedPlugin(_gate)]);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var library = await CreateLibraryAsync(running);
        Directory.Delete(_folder, recursive: true);

        // Act
        using var first = await running.Client.PostAsync($"/api/v1/libraries/{library.Id}/scan", null, Cancel);
        var status = await WaitUntilIdleAsync(running, library.Id);
        using var second = await running.Client.PostAsync($"/api/v1/libraries/{library.Id}/scan", null, Cancel);

        // Assert
        first.StatusCode.Should().Be(HttpStatusCode.Accepted);
        status.LastSummary!.OfflineRoots.Should().ContainSingle();
        second.StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    private async Task<LibraryDto> CreateLibraryAsync(RunningHost running)
    {
        using var created = await running.Client.PostAsJsonAsync(
            "/api/v1/libraries",
            new CreateLibraryRequest("Filmovi", MediaType.Video, [new LibraryRootDto(StorageKind.Local, _folder)], Stratos.Sdk.Libraries.LibraryContent.Films),
            StratosJson.Options,
            Cancel);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
    }

    private static async Task<ScanStatusDto> WaitUntilIdleAsync(RunningHost running, Guid libraryId)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(Timeout);
        while (true)
        {
            var status = (await running.Client.GetFromJsonAsync<ScanStatusDto>($"/api/v1/libraries/{libraryId}/scan", StratosJson.Options, timeout.Token))!;
            if (!status.IsRunning && status.LastFinishedAt is not null)
            {
                return status;
            }

            await Task.Delay(25, timeout.Token);
        }
    }

    private static async Task<HttpResponseMessage> SendAsync(RunningHost running, TokenResponse? token, HttpMethod method, string url)
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token.AccessToken);
        using var client = running.NewClient();
        return await client.SendAsync(request, Cancel);
    }

    /// <summary>A Video domain provider that takes every <c>.mkv</c> file as a movie, and waits for the gate before it resolves one.</summary>
    private sealed class GatedPlugin(TaskCompletionSource gate) : IStratosPlugin
    {
        public PluginDescriptor Descriptor { get; } = new("scan_endpoint_test", "Scan endpoint test", "1.0.0", PluginKind.DomainProvider, MediaType.Video);

        public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        {
            services.AddSingleton<IMediaScanner, Scanner>();
            services.AddSingleton<IItemResolver>(new Resolver(gate));
        }

        private sealed class Scanner : IMediaScanner
        {
            public MediaType MediaType => MediaType.Video;

            public ValueTask<ScanDecision> InspectAsync(ScanEntry entry, CancellationToken cancellationToken = default) =>
                ValueTask.FromResult(entry.IsDirectory ? ScanDecision.Descend
                    : entry.Name.EndsWith(".mkv", StringComparison.Ordinal) ? ScanDecision.Resolve
                    : ScanDecision.Skip);
        }

        private sealed class Resolver(TaskCompletionSource gate) : IItemResolver
        {
            public MediaType MediaType => MediaType.Video;

            public async ValueTask<ItemResolution?> ResolveAsync(ScanEntry entry, CancellationToken cancellationToken = default)
            {
                await gate.Task.WaitAsync(cancellationToken);
                return new ItemResolution(new ItemIdentity(ItemKind.Movie, Path.GetFileNameWithoutExtension(entry.Name)));
            }
        }
    }
}
