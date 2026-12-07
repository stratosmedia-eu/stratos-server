// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Items;
using Stratos.Core.Playback;
using Stratos.MediaServer.Realtime;
using Stratos.MediaServer.Tests.Streaming;
using Stratos.Sdk;
using Stratos.Sdk.Progress;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Progress;

/// <summary>Progress reporting over REST and the hub (PROG-01), on a started host.</summary>
public sealed class ProgressEndpointTests : IDisposable
{
    private const long Minute = 60_000;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-progress-tests-{Guid.NewGuid():N}");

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
    /// Verifies the REST flow: a report is stored, a second one inside the interval is not (but a pause is), 90 % marks the
    /// item played with position 0, and the manual marks switch it back and forth.
    /// </summary>
    [Fact]
    public async Task Progress_ReportsAndMarks_AreStoredByTheRules()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var item = await AddFilmAsync(world, "Dune", "Dune/Dune.mkv");
        var profile = world.Claim("profile");

        // Act + Assert
        (await ReportAsync(world, item, 10 * Minute)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await StateAsync(world, profile, item))!.PositionMs.Should().Be(10 * Minute);

        world.Clock.Advance(TimeSpan.FromSeconds(3));
        await ReportAsync(world, item, 10 * Minute + 3000);
        (await StateAsync(world, profile, item))!.PositionMs.Should().Be(10 * Minute, "a second report inside the interval is not written");

        await ReportAsync(world, item, 10 * Minute + 4000, paused: true);
        (await StateAsync(world, profile, item))!.PositionMs.Should().Be(10 * Minute + 4000, "a pause is always written");

        await ReportAsync(world, item, 95 * Minute);
        (await StateAsync(world, profile, item)).Should().Match<PlaybackState>(state => state.IsPlayed && state.PositionMs == 0);

        using var unplayed = await world.Client.DeleteAsync($"/api/v1/accounts/me/played/{item}", Cancel);
        (await StateAsync(world, profile, item)).Should().Match<PlaybackState>(state => !state.IsPlayed && state.PositionMs == 0);
        using var played = await world.Client.PostAsync($"/api/v1/accounts/me/played/{item}", content: null, Cancel);
        (await StateAsync(world, profile, item))!.IsPlayed.Should().BeTrue();
        unplayed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        played.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // The summary of the item now says so.
        var detail = await world.Client.GetFromJsonAsync<Stratos.Sdk.Items.MediaItemDetailDto>($"/api/v1/items/{item}", StratosJson.Options, Cancel);
        detail!.UserData.Should().Be(new UserItemDataDto(0, true, detail.UserData!.LastPlayedAt));
    }

    /// <summary>
    /// Verifies <c>GET /accounts/me/progress/{itemId}</c> (CONST-01): never played is zero and not played without a time, a report
    /// shows its position and <c>lastPlayedAt</c>, and an unknown or hidden item is 404.
    /// </summary>
    [Fact]
    public async Task GetProgress_OwnHiddenAndNeverPlayed_AnswersByTheRules()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var item = await AddFilmAsync(world, "Dune", "Dune/Dune.mkv");
        var guest = world.WithToken(await world.GuestAsync());

        // Act
        var never = await world.Client.GetFromJsonAsync<UserItemDataDto>($"/api/v1/accounts/me/progress/{item}", StratosJson.Options, Cancel);
        await ReportAsync(world, item, 10 * Minute);
        var reported = await world.Client.GetFromJsonAsync<UserItemDataDto>($"/api/v1/accounts/me/progress/{item}", StratosJson.Options, Cancel);
        using var unknown = await world.Client.GetAsync($"/api/v1/accounts/me/progress/{Guid.CreateVersion7()}", Cancel);
        using var hidden = await guest.GetAsync($"/api/v1/accounts/me/progress/{item}", Cancel);

        // Assert
        never.Should().Be(new UserItemDataDto(0, false));
        reported!.PositionMs.Should().Be(10 * Minute);
        reported.IsPlayed.Should().BeFalse();
        reported.LastPlayedAt.Should().NotBeNull();
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies the refusals: unknown item, a hidden item, no token, and a negative position.</summary>
    [Fact]
    public async Task Progress_UnknownHiddenOrBad_IsRefused()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var item = await AddFilmAsync(world, "Dune", "Dune/Dune.mkv");
        var guest = world.WithToken(await world.GuestAsync());

        // Act
        var unknown = await ReportAsync(world, Guid.CreateVersion7(), 5 * Minute);
        var negative = await ReportAsync(world, item, -5);
        using var hidden = await guest.PostAsJsonAsync("/api/v1/accounts/me/progress", new ProgressReport(item, 5 * Minute), StratosJson.Options, Cancel);
        using var anonymous = await world.Anonymous().PostAsJsonAsync("/api/v1/accounts/me/progress", new ProgressReport(item, 5 * Minute), StratosJson.Options, Cancel);
        using var markHidden = await guest.PostAsync($"/api/v1/accounts/me/played/{item}", content: null, Cancel);

        // Assert
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        negative.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        markHidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies that a report over the hub is stored and reaches another connection of the same profile as <c>PlaybackSync</c>.</summary>
    [Fact]
    public async Task Hub_ReportProgress_StoresAndSyncsTheProfilesOtherDevices()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var item = await AddFilmAsync(world, "Dune", "Dune/Dune.mkv");
        var profile = world.Claim("profile");
        var synced = new TaskCompletionSource<(Guid ItemId, long Position, bool Paused)>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var tv = Connect(world);
        await using var phone = Connect(world);
        tv.On<Guid, long, bool>(nameof(IStratosClient.PlaybackSync), (id, position, paused) => synced.TrySetResult((id, position, paused)));
        await tv.StartAsync(Cancel);
        await phone.StartAsync(Cancel);

        // Act
        await phone.InvokeAsync("ReportProgress", new ProgressReport(item, 20 * Minute, IsPaused: true), Cancel);
        var received = await synced.Task.WaitAsync(TimeSpan.FromSeconds(60), Cancel);
        var refused = await Assert.ThrowsAsync<HubException>(() => phone.InvokeAsync("ReportProgress", new ProgressReport(Guid.CreateVersion7(), Minute), Cancel));

        // Assert
        received.Should().Be((item, 20 * Minute, true));
        (await StateAsync(world, profile, item))!.PositionMs.Should().Be(20 * Minute);
        refused.Message.Should().Contain("mediaItem.notFound");
    }

    private static HubConnection Connect(StreamWorld world) =>
        new HubConnectionBuilder()
            .WithUrl(new Uri(world.Client.BaseAddress!, StratosHub.Path), options => options.AccessTokenProvider = () => Task.FromResult<string?>(world.AccessToken))
            .AddJsonProtocol(options => StratosJson.Apply(options.PayloadSerializerOptions))
            .Build();

    private static async Task<Guid> AddFilmAsync(StreamWorld world, string title, string path)
    {
        var item = MediaItem.Create(Guid.CreateVersion7(), world.LocalLibrary.Id, ItemKind.Movie, title, world.Clock.GetUtcNow(), rootId: world.LocalLibrary.Roots[0].Id, path: path, durationMs: 100 * Minute).Value;
        (await world.Services.GetRequiredService<IMediaItemRepository>().AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        return item.Id;
    }

    private static Task<HttpResponseMessage> ReportAsync(StreamWorld world, Guid item, long positionMs, bool paused = false) =>
        world.Client.PostAsJsonAsync("/api/v1/accounts/me/progress", new ProgressReport(item, positionMs, paused), StratosJson.Options, Cancel);

    private static async Task<PlaybackState?> StateAsync(StreamWorld world, Guid profile, Guid item)
    {
        await using var scope = world.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IPlaybackStateRepository>().GetAsync(profile, item, Cancel);
    }
}
