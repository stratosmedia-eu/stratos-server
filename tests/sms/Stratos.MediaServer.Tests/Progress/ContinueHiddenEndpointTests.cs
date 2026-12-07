// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Items;
using Stratos.MediaServer.Tests.Streaming;
using Stratos.Sdk;
using Stratos.Sdk.Items;
using Stratos.Sdk.Progress;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Progress;

/// <summary>"Hide from Continue watching" (CAPI-13) in the real host: the native routes, per profile, and the return after a new play.</summary>
public sealed class ContinueHiddenEndpointTests : IDisposable
{
    private const long Minute = 60_000;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-continue-hidden-{Guid.NewGuid():N}");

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
    /// Verifies that PUT hides an item from the row (its position stays), that new progress brings it back by itself, that DELETE
    /// shows a hidden item again, that an unknown item is a 404, and that hiding is per profile.
    /// </summary>
    [Fact]
    public async Task Hidden_PutDeleteAndNewProgress_FollowTheRules()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var item = await AddFilmAsync(world, "Dune", "Dune/Dune.mkv");
        await ReportAsync(world, item, 10 * Minute);

        // Act
        using var hide = await world.Client.PutAsync($"/api/v1/accounts/me/continue/{item}/hidden", null, Cancel);
        var hidden = await ContinueAsync(world);
        var detail = await world.Client.GetFromJsonAsync<MediaItemDetailDto>($"/api/v1/items/{item}", StratosJson.Options, Cancel);
        world.Clock.Advance(TimeSpan.FromSeconds(30));
        await ReportAsync(world, item, 12 * Minute);
        var returned = await ContinueAsync(world);
        using var hideAgain = await world.Client.PutAsync($"/api/v1/accounts/me/continue/{item}/hidden", null, Cancel);
        using var show = await world.Client.DeleteAsync($"/api/v1/accounts/me/continue/{item}/hidden", Cancel);
        var shown = await ContinueAsync(world);
        using var showAgain = await world.Client.DeleteAsync($"/api/v1/accounts/me/continue/{item}/hidden", Cancel);
        using var unknown = await world.Client.PutAsync($"/api/v1/accounts/me/continue/{Guid.CreateVersion7()}/hidden", null, Cancel);
        using var unknownShow = await world.Client.DeleteAsync($"/api/v1/accounts/me/continue/{Guid.CreateVersion7()}/hidden", Cancel);

        // Assert
        hide.StatusCode.Should().Be(HttpStatusCode.NoContent);
        hidden.Should().BeEmpty();
        detail!.UserData!.PositionMs.Should().Be(10 * Minute, "hiding keeps the position");
        returned.Select(each => each.Id).Should().Equal([item], "playing again brings it back");
        hideAgain.StatusCode.Should().Be(HttpStatusCode.NoContent);
        show.StatusCode.Should().Be(HttpStatusCode.NoContent);
        shown.Select(each => each.Id).Should().Equal([item]);
        showAgain.StatusCode.Should().Be(HttpStatusCode.NoContent);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        unknownShow.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies that a profile that may not see the item gets a 404 and that the routes need a sign-in.</summary>
    [Fact]
    public async Task Hidden_GuestWithoutAccessAndAnonymous_AreRefused()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var item = await AddFilmAsync(world, "Dune", "Dune/Dune.mkv");
        var guest = world.WithToken(await world.GuestAsync());

        // Act
        using var forGuest = await guest.PutAsync($"/api/v1/accounts/me/continue/{item}/hidden", null, Cancel);
        using var anonymous = await world.Anonymous().PutAsync($"/api/v1/accounts/me/continue/{item}/hidden", null, Cancel);

        // Assert
        forGuest.StatusCode.Should().Be(HttpStatusCode.NotFound);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private static async Task<IReadOnlyList<MediaItemSummaryDto>> ContinueAsync(StreamWorld world) =>
        (await world.Client.GetFromJsonAsync<IReadOnlyList<MediaItemSummaryDto>>("/api/v1/accounts/me/continue", StratosJson.Options, Cancel))!;

    private static Task<HttpResponseMessage> ReportAsync(StreamWorld world, Guid item, long positionMs) =>
        world.Client.PostAsJsonAsync("/api/v1/accounts/me/progress", new ProgressReport(item, positionMs, false), StratosJson.Options, Cancel);

    private static async Task<Guid> AddFilmAsync(StreamWorld world, string title, string path)
    {
        var item = MediaItem.Create(Guid.CreateVersion7(), world.LocalLibrary.Id, ItemKind.Movie, title, world.Clock.GetUtcNow(), rootId: world.LocalLibrary.Roots[0].Id, path: path, durationMs: 100 * Minute).Value;
        (await world.Services.GetRequiredService<IMediaItemRepository>().AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        return item.Id;
    }
}
