// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Items;
using Stratos.MediaServer.Tests.Streaming;
using Stratos.Sdk;
using Stratos.Sdk.Home;
using Stratos.Sdk.Items;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Progress;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Progress;

/// <summary>The home rows (PROG-02): continue watching, next up, and the list of rows, on a started host.</summary>
public sealed class HomeEndpointTests : IDisposable
{
    private const long Minute = 60_000;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-home-tests-{Guid.NewGuid():N}");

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
    /// Verifies the three endpoints on a profile that has a film in progress, a series with its first episode played, and a
    /// guest who sees nothing: the right items in the right rows, the rows in the fixed order, and nothing for the guest.
    /// </summary>
    [Fact]
    public async Task Home_ProgressOfAProfile_FillsTheRowsInOrder()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var series = await AddAsync(world, ItemKind.Series, "Severance", parentId: null, index: null, path: null);
        var season = await AddAsync(world, ItemKind.Season, "Season 1", series, 1, path: null);
        var first = await AddAsync(world, ItemKind.Episode, "Hello, Ms. Cobel", season, 1, "Severance/S01E01.mkv");
        var second = await AddAsync(world, ItemKind.Episode, "Goodbye, Mrs. Selvig", season, 2, "Severance/S01E02.mkv");
        var guest = world.WithToken(await world.GuestAsync());

        // Before any progress the home has only the recently added rows (the world has two libraries).
        var before = await GetAsync<IReadOnlyList<HomeRowDto>>(world.Client, "/api/v1/accounts/me/home");

        // Act
        using var played = await world.Client.PostAsync($"/api/v1/accounts/me/played/{first}", content: null, Cancel);
        using var started = await world.Client.PostAsJsonAsync("/api/v1/accounts/me/progress", new ProgressReport(world.LocalFilm.Id, 12 * Minute), StratosJson.Options, Cancel);
        var resume = await GetAsync<IReadOnlyList<MediaItemSummaryDto>>(world.Client, "/api/v1/accounts/me/continue");
        var next = await GetAsync<IReadOnlyList<MediaItemSummaryDto>>(world.Client, "/api/v1/accounts/me/next-up");
        var rows = await GetAsync<IReadOnlyList<HomeRowDto>>(world.Client, "/api/v1/accounts/me/home");
        var guestRows = await GetAsync<IReadOnlyList<HomeRowDto>>(guest, "/api/v1/accounts/me/home");
        var guestResume = await GetAsync<IReadOnlyList<MediaItemSummaryDto>>(guest, "/api/v1/accounts/me/continue");
        using var badLimit = await world.Client.GetAsync("/api/v1/accounts/me/continue?limit=0", Cancel);

        // Assert
        played.StatusCode.Should().Be(HttpStatusCode.NoContent);
        started.StatusCode.Should().Be(HttpStatusCode.NoContent);
        before.Select(row => row.Kind).Should().OnlyContain(kind => kind == HomeRowKind.RecentlyAdded, "one row per library with items, and nothing started yet");
        resume.Select(item => item.Id).Should().Equal(world.LocalFilm.Id);
        resume[0].UserData!.PositionMs.Should().Be(12 * Minute);
        next.Select(item => item.Id).Should().Equal(second);
        (next[0].SeriesTitle, next[0].SeasonNumber, next[0].EpisodeNumber).Should().Be(("Severance", 1, 2));
        rows.Select(row => row.Kind).Should().Equal(HomeRowKind.ContinueWatching, HomeRowKind.NextUp, HomeRowKind.RecentlyAdded, HomeRowKind.RecentlyAdded);
        rows[0].Path.Should().Be("/api/v1/accounts/me/continue");
        rows.Skip(2).Select(row => row.LibraryId).Should().Contain(world.LocalLibrary.Id);
        rows.Single(row => row.LibraryId == world.LocalLibrary.Id).Title.Should().Be(world.LocalLibrary.Name);
        guestRows.Should().BeEmpty();
        guestResume.Should().BeEmpty();
        badLimit.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// Verifies the watch history (OREQ-06): the played items of the asking profile, the last played first, in pages that follow
    /// the paging rules; an item in progress is not in it, and a profile that sees nothing gets an empty page.
    /// </summary>
    [Fact]
    public async Task History_PlayedItems_ListTheLastPlayedFirstInPages()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var series = await AddAsync(world, ItemKind.Series, "Andor", parentId: null, index: null, path: null);
        var season = await AddAsync(world, ItemKind.Season, "Season 1", series, 1, path: null);
        var first = await AddAsync(world, ItemKind.Episode, "Kassa", season, 1, "Andor/S01E01.mkv");
        var second = await AddAsync(world, ItemKind.Episode, "That Would Be Me", season, 2, "Andor/S01E02.mkv");
        var guest = world.WithToken(await world.GuestAsync());

        // Act
        using var playedFirst = await world.Client.PostAsync($"/api/v1/accounts/me/played/{first}", content: null, Cancel);
        world.Clock.Advance(TimeSpan.FromMinutes(5));
        using var playedSecond = await world.Client.PostAsync($"/api/v1/accounts/me/played/{second}", content: null, Cancel);
        using var started = await world.Client.PostAsJsonAsync("/api/v1/accounts/me/progress", new ProgressReport(world.LocalFilm.Id, 12 * Minute), StratosJson.Options, Cancel);
        var all = await GetAsync<PagedResult<MediaItemSummaryDto>>(world.Client, "/api/v1/accounts/me/history");
        var secondPage = await GetAsync<PagedResult<MediaItemSummaryDto>>(world.Client, "/api/v1/accounts/me/history?page=2&pageSize=1");
        var guestHistory = await GetAsync<PagedResult<MediaItemSummaryDto>>(guest, "/api/v1/accounts/me/history");
        using var badPage = await world.Client.GetAsync("/api/v1/accounts/me/history?pageSize=101", Cancel);

        // Assert
        playedFirst.StatusCode.Should().Be(HttpStatusCode.NoContent);
        playedSecond.StatusCode.Should().Be(HttpStatusCode.NoContent);
        started.StatusCode.Should().Be(HttpStatusCode.NoContent);
        all.Items.Select(item => item.Id).Should().Equal(second, first);
        (all.Page, all.PageSize, all.TotalItems, all.TotalPages).Should().Be((1, 20, 2, 1));
        secondPage.Items.Select(item => item.Id).Should().Equal(first);
        (secondPage.PageSize, secondPage.TotalPages).Should().Be((1, 2));
        guestHistory.Items.Should().BeEmpty();
        badPage.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// Verifies <c>next-up?seriesId=</c>: the first episode of a series not started, the one after a played episode, and a 404
    /// for an unknown id, an id that is no series, and a series the guest may not see.
    /// </summary>
    [Fact]
    public async Task NextUp_WithSeriesId_AnswersOneSeriesOrNotFound()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var series = await AddAsync(world, ItemKind.Series, "Foundation", parentId: null, index: null, path: null);
        var season = await AddAsync(world, ItemKind.Season, "Season 1", series, 1, path: null);
        var first = await AddAsync(world, ItemKind.Episode, "The Emperor's Peace", season, 1, "Foundation/S01E01.mkv");
        var second = await AddAsync(world, ItemKind.Episode, "Preparing to Live", season, 2, "Foundation/S01E02.mkv");
        var guest = world.WithToken(await world.GuestAsync());

        // Act
        var notStarted = await GetAsync<IReadOnlyList<MediaItemSummaryDto>>(world.Client, $"/api/v1/accounts/me/next-up?seriesId={series}");
        using var played = await world.Client.PostAsync($"/api/v1/accounts/me/played/{first}", content: null, Cancel);
        var after = await GetAsync<IReadOnlyList<MediaItemSummaryDto>>(world.Client, $"/api/v1/accounts/me/next-up?seriesId={series}");
        using var unknown = await world.Client.GetAsync($"/api/v1/accounts/me/next-up?seriesId={Guid.CreateVersion7()}", Cancel);
        using var notASeries = await world.Client.GetAsync($"/api/v1/accounts/me/next-up?seriesId={season}", Cancel);
        using var hidden = await guest.GetAsync($"/api/v1/accounts/me/next-up?seriesId={series}", Cancel);

        // Assert
        played.StatusCode.Should().Be(HttpStatusCode.NoContent);
        notStarted.Select(item => item.Id).Should().Equal(first);
        after.Select(item => item.Id).Should().Equal(second);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        notASeries.StatusCode.Should().Be(HttpStatusCode.NotFound);
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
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
