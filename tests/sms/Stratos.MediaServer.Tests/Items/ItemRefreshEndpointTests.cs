// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Items;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Plugins;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Items;

/// <summary><c>POST /api/v1/items/{id}/refresh</c> (GAPS #101) in the real host.</summary>
public sealed class ItemRefreshEndpointTests : IDisposable
{
    private const string GuestEmail = "guest@example.test";
    private const string GuestPassword = "Plava-Kruska-2027?";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private readonly string _media = Path.Combine(Path.GetTempPath(), $"stratos-refresh-media-{Guid.NewGuid():N}");

    /// <summary>Creates the folder with one film.</summary>
    public ItemRefreshEndpointTests()
    {
        Directory.CreateDirectory(_media);
        File.WriteAllText(Path.Combine(_media, "Arrival (2016).mkv"), "not really a video");
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_media))
        {
            Directory.Delete(_media, recursive: true);
        }
    }

    /// <summary>Verifies that an admin's refresh of an item answers 202.</summary>
    [Fact]
    public async Task Refresh_AsAdmin_AnswersAccepted()
    {
        // Arrange
        using var host = TestHost.Create([new VideoPlugin()]);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var item = await ScanAsync(running);

        // Act
        using var response = await running.Client.PostAsync($"/api/v1/items/{item}/refresh", null, Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    /// <summary>Verifies that an unknown item is a 404 with Problem Details.</summary>
    [Fact]
    public async Task Refresh_UnknownItem_AnswersNotFoundProblem()
    {
        // Arrange
        using var host = TestHost.Create([new VideoPlugin()]);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);

        // Act
        using var response = await running.Client.PostAsync($"/api/v1/items/{Guid.CreateVersion7()}/refresh", null, Cancel);
        var body = await response.Content.ReadAsStringAsync(Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        body.Should().Contain("\"status\":404");
    }

    /// <summary>Verifies that only server admins refresh: a guest gets 403 and a request without a token 401.</summary>
    [Fact]
    public async Task Refresh_NotServerAdmin_IsRefused()
    {
        // Arrange
        using var host = TestHost.Create([new VideoPlugin()]);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var item = await ScanAsync(running);
        (await running.Client.PostAsJsonAsync("/api/v1/accounts", new CreateAccountRequest(GuestEmail, GuestPassword, "Gost"), StratosJson.Options, Cancel)).EnsureSuccessStatusCode();
        var login = new SignInRequest(GuestEmail, GuestPassword, new DeviceInfoDto(Guid.CreateVersion7(), "Phone", "SMP", "1.0"));
        using var signedIn = await running.NewClient().PostAsJsonAsync("/api/v1/auth/sign-in", login, StratosJson.Options, Cancel);
        var guest = (await signedIn.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
        using var asGuest = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/items/{item}/refresh");
        asGuest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", guest.AccessToken);

        // Act
        using var forbidden = await running.NewClient().SendAsync(asGuest, Cancel);
        using var anonymous = await running.NewClient().PostAsync($"/api/v1/items/{item}/refresh", null, Cancel);

        // Assert
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private async Task<Guid> ScanAsync(RunningHost running)
    {
        using var created = await running.Client.PostAsJsonAsync(
            "/api/v1/libraries",
            new CreateLibraryRequest("Filmovi", MediaType.Video, [new LibraryRootDto(StorageKind.Local, _media)], Stratos.Sdk.Libraries.LibraryContent.Films),
            StratosJson.Options,
            Cancel);
        var library = (await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
        (await running.Client.PostAsync($"/api/v1/libraries/{library.Id}/scan", null, Cancel)).EnsureSuccessStatusCode();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(Timeout);
        while (true)
        {
            var page = (await running.Client.GetFromJsonAsync<PagedResult<MediaItemSummaryDto>>($"/api/v1/libraries/{library.Id}/items", StratosJson.Options, timeout.Token))!;
            if (page.Items.Count > 0)
            {
                return page.Items[0].Id;
            }

            await Task.Delay(25, timeout.Token);
        }
    }

    /// <summary>A Video domain provider that takes every <c>.mkv</c> file as a movie.</summary>
    private sealed class VideoPlugin : IStratosPlugin
    {
        public PluginDescriptor Descriptor { get; } = new("refresh_endpoint_test", "Refresh endpoint test", "1.0.0", PluginKind.DomainProvider, MediaType.Video);

        public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        {
            services.AddSingleton<IMediaScanner, Scanner>();
            services.AddSingleton<IItemResolver, Resolver>();
        }

        private sealed class Scanner : IMediaScanner
        {
            public MediaType MediaType => MediaType.Video;

            public ValueTask<ScanDecision> InspectAsync(ScanEntry entry, CancellationToken cancellationToken = default) =>
                ValueTask.FromResult(entry.IsDirectory ? ScanDecision.Descend : entry.Name.EndsWith(".mkv", StringComparison.Ordinal) ? ScanDecision.Resolve : ScanDecision.Skip);
        }

        private sealed class Resolver : IItemResolver
        {
            public MediaType MediaType => MediaType.Video;

            public ValueTask<ItemResolution?> ResolveAsync(ScanEntry entry, CancellationToken cancellationToken = default) =>
                ValueTask.FromResult<ItemResolution?>(new ItemResolution(new ItemIdentity(ItemKind.Movie, Path.GetFileNameWithoutExtension(entry.Name))));
        }
    }
}
