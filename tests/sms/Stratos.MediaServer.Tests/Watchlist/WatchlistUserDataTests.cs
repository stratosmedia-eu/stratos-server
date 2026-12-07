// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Items;
using Stratos.MediaServer.Tests.Streaming;
using Stratos.Sdk;
using Stratos.Sdk.Collections;
using Stratos.Sdk.Items;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Progress;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Watchlist;

/// <summary>
/// <c>userData.inWatchlist</c> (CAPI-17) on the rows that are not plain item lists: home continue, next up (list and
/// <c>seriesId</c>), history and collection titles. An item on the asking profile's list carries it; an item that is not
/// on it does not.
/// </summary>
public sealed class WatchlistUserDataTests : IDisposable
{
    private const long Minute = 60_000;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-watchlist-userdata-{Guid.NewGuid():N}");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies that the continue row and the next-up row (list and <c>seriesId</c>) carry <c>inWatchlist</c> only on the watched items.</summary>
    [Fact]
    public async Task ContinueAndNextUp_WatchlistedItems_CarryInWatchlist()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var series = await AddAsync(world, ItemKind.Series, "Severance", parentId: null, index: null, path: null);
        var season = await AddAsync(world, ItemKind.Season, "Season 1", series, 1, path: null);
        var first = await AddAsync(world, ItemKind.Episode, "Hello, Ms. Cobel", season, 1, "Severance/S01E01.mkv");
        var second = await AddAsync(world, ItemKind.Episode, "Goodbye, Mrs. Selvig", season, 2, "Severance/S01E02.mkv");
        using var played = await world.Client.PostAsync($"/api/v1/accounts/me/played/{first}", content: null, Cancel);
        using var started = await world.Client.PostAsJsonAsync("/api/v1/accounts/me/progress", new ProgressReport(world.LocalFilm.Id, 12 * Minute), StratosJson.Options, Cancel);
        using var listedFilm = await world.Client.PutAsync($"/api/v1/accounts/me/watchlist/{world.LocalFilm.Id}", null, Cancel);
        using var listedNext = await world.Client.PutAsync($"/api/v1/accounts/me/watchlist/{second}", null, Cancel);

        // Act
        var continueRow = await GetAsync<IReadOnlyList<MediaItemSummaryDto>>(world.Client, "/api/v1/accounts/me/continue");
        var nextUp = await GetAsync<IReadOnlyList<MediaItemSummaryDto>>(world.Client, "/api/v1/accounts/me/next-up");
        var nextUpOfSeries = await GetAsync<IReadOnlyList<MediaItemSummaryDto>>(world.Client, $"/api/v1/accounts/me/next-up?seriesId={series}");

        // Assert
        played.StatusCode.Should().Be(HttpStatusCode.NoContent);
        started.StatusCode.Should().Be(HttpStatusCode.NoContent);
        listedFilm.StatusCode.Should().Be(HttpStatusCode.NoContent);
        listedNext.StatusCode.Should().Be(HttpStatusCode.NoContent);
        continueRow.Single(item => item.Id == world.LocalFilm.Id).UserData!.InWatchlist.Should().BeTrue();
        nextUp.Single(item => item.Id == second).UserData!.InWatchlist.Should().BeTrue();
        nextUpOfSeries.Single(item => item.Id == second).UserData!.InWatchlist.Should().BeTrue();
        nextUp.Should().NotContain(item => item.Id != second && item.UserData != null && item.UserData.InWatchlist == true);
    }

    /// <summary>Verifies that a history row carries <c>inWatchlist</c> on the watched item and not on the other.</summary>
    [Fact]
    public async Task History_WatchlistedItem_CarriesInWatchlistAndTheOtherDoesNot()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var series = await AddAsync(world, ItemKind.Series, "Andor", parentId: null, index: null, path: null);
        var season = await AddAsync(world, ItemKind.Season, "Season 1", series, 1, path: null);
        var first = await AddAsync(world, ItemKind.Episode, "Kassa", season, 1, "Andor/S01E01.mkv");
        var second = await AddAsync(world, ItemKind.Episode, "That Would Be Me", season, 2, "Andor/S01E02.mkv");
        using var playedFirst = await world.Client.PostAsync($"/api/v1/accounts/me/played/{first}", content: null, Cancel);
        using var playedSecond = await world.Client.PostAsync($"/api/v1/accounts/me/played/{second}", content: null, Cancel);
        using var listed = await world.Client.PutAsync($"/api/v1/accounts/me/watchlist/{first}", null, Cancel);

        // Act
        var history = await GetAsync<PagedResult<MediaItemSummaryDto>>(world.Client, "/api/v1/accounts/me/history");

        // Assert
        playedFirst.StatusCode.Should().Be(HttpStatusCode.NoContent);
        playedSecond.StatusCode.Should().Be(HttpStatusCode.NoContent);
        listed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        history.Items.Single(item => item.Id == first).UserData!.InWatchlist.Should().BeTrue();
        history.Items.Single(item => item.Id == second).UserData?.InWatchlist.Should().NotBe(true);
    }

    /// <summary>Verifies that the titles of a collection detail carry <c>inWatchlist</c> on the watched title and not on the other.</summary>
    [Fact]
    public async Task CollectionDetail_WatchlistedTitle_CarriesInWatchlistAndTheOtherDoesNot()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var series = await AddAsync(world, ItemKind.Series, "Foundation", parentId: null, index: null, path: null);
        var season = await AddAsync(world, ItemKind.Season, "Season 1", series, 1, path: null);
        var first = await AddAsync(world, ItemKind.Episode, "The Emperor's Peace", season, 1, "Foundation/S01E01.mkv");
        var second = await AddAsync(world, ItemKind.Episode, "Preparing to Live", season, 2, "Foundation/S01E02.mkv");
        using var created = await world.Client.PostAsJsonAsync("/api/v1/collections", new CreateCollectionRequest("Watch", ItemIds: [first, second]), StratosJson.Options, Cancel);
        var id = (await created.Content.ReadFromJsonAsync<CollectionDetailDto>(StratosJson.Options, Cancel))!.Collection.Id;
        using var listed = await world.Client.PutAsync($"/api/v1/accounts/me/watchlist/{second}", null, Cancel);

        // Act
        var detail = await GetAsync<CollectionDetailDto>(world.Client, $"/api/v1/collections/{id}");

        // Assert
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        listed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        detail.Items.Single(item => item.Id == second).UserData!.InWatchlist.Should().BeTrue();
        detail.Items.Single(item => item.Id == first).UserData?.InWatchlist.Should().NotBe(true);
    }

    private static async Task<T> GetAsync<T>(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url, Cancel);
        response.StatusCode.Should().Be(HttpStatusCode.OK, url);
        return (await response.Content.ReadFromJsonAsync<T>(StratosJson.Options, Cancel))!;
    }

    private static async Task<Guid> AddAsync(StreamWorld world, ItemKind kind, string title, Guid? parentId, int? index, string? path)
    {
        var item = MediaItem.Create(
            Guid.CreateVersion7(),
            world.LocalLibrary.Id,
            kind,
            title,
            world.Clock.GetUtcNow(),
            parentId,
            rootId: path is null ? null : world.LocalLibrary.Roots[0].Id,
            path: path,
            indexNumber: index).Value;
        (await world.Services.GetRequiredService<IMediaItemRepository>().AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        return item.Id;
    }
}
