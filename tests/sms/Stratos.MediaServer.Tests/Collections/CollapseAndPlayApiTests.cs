// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Playback;
using Stratos.MediaServer.Tests.Auth;
using Stratos.MediaServer.Tests.Streaming;
using Stratos.Sdk;
using Stratos.Sdk.Collections;
using Stratos.Sdk.Items;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Collections;

/// <summary>
/// Collapse and play, end to end (COLL-03): the native library list shows a collection instead of its titles when the library
/// says so, and <c>GET /api/v1/collections/{id}/play-queue</c> continues where the profile left off.
/// </summary>
public sealed class CollapseAndPlayApiTests : IDisposable
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-collapse-{Guid.NewGuid():N}");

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
    /// Verifies the acceptance through the API: a library of five films, three in one collection, lists five entries with the
    /// switch off and three with it on (the collection as kind <c>collection</c>); the play queue of the collection lists the
    /// three in release order and, after the first is played, starts at the second.
    /// </summary>
    [Fact]
    public async Task LibraryList_CollapseOn_ShowsOneEntryForTheCollectionAndPlaysItInOrder()
    {
        // Arrange
        Directory.CreateDirectory(_folder);
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var library = await CreateLibraryAsync(running);
        var items = running.App.Services.GetRequiredService<IMediaItemRepository>();
        var root = (await running.App.Services.GetRequiredService<ILibraryRepository>().GetByIdAsync(library.Id, Cancel))!.Roots[0].Id;
        var third = await AddFilmAsync(items, library.Id, root, "Saga 3", 2020);
        var first = await AddFilmAsync(items, library.Id, root, "Saga 1", 2010);
        var second = await AddFilmAsync(items, library.Id, root, "Saga 2", 2015);
        await AddFilmAsync(items, library.Id, root, "Other", 2000);
        await AddFilmAsync(items, library.Id, root, "Another", 1990);
        using var created = await running.Client.PostAsJsonAsync(
            "/api/v1/collections", new CreateCollectionRequest("Saga", CollectionOwner.Server, ItemIds: [third, first, second]), StratosJson.Options, Cancel);
        var collection = (await created.Content.ReadFromJsonAsync<CollectionDetailDto>(StratosJson.Options, Cancel))!.Collection.Id;

        // Act
        var plain = await GetAsync<PagedResult<MediaItemSummaryDto>>(running, $"/api/v1/libraries/{library.Id}/items");
        using var switched = await running.Client.PutAsJsonAsync($"/api/v1/libraries/{library.Id}/collection-settings", new LibraryCollectionSettingsDto(false, 2, true), StratosJson.Options, Cancel);
        var collapsed = await GetAsync<PagedResult<MediaItemSummaryDto>>(running, $"/api/v1/libraries/{library.Id}/items");
        var fresh = await GetAsync<CollectionPlayQueueDto>(running, $"/api/v1/collections/{collection}/play-queue");
        await running.App.Services.GetRequiredService<IPlaybackStateRepository>().SaveAsync(
            PlaybackState.Create(StreamWorld.Claim(running.Client.DefaultRequestHeaders.Authorization!.Parameter!, "profile"), first, 7_000_000, true, _now).Value,
            Cancel);
        var resumed = await GetAsync<CollectionPlayQueueDto>(running, $"/api/v1/collections/{collection}/play-queue");
        using var missing = await running.Client.GetAsync($"/api/v1/collections/{Guid.CreateVersion7()}/play-queue", Cancel);

        // Assert
        plain.TotalItems.Should().Be(5);
        plain.Items.Select(item => item.Kind).Should().OnlyContain(kind => kind == ItemKind.Movie);
        switched.StatusCode.Should().Be(HttpStatusCode.OK);
        collapsed.TotalItems.Should().Be(3);
        collapsed.Items.Select(item => (item.Title, item.Kind)).Should().Equal(("Another", ItemKind.Movie), ("Other", ItemKind.Movie), ("Saga", ItemKind.Collection));
        collapsed.Items[2].Id.Should().Be(collection);
        fresh.ItemIds.Should().Equal(first, second, third);
        (fresh.StartIndex, fresh.StartPositionMs).Should().Be((0, 0L));
        (resumed.StartIndex, resumed.StartPositionMs).Should().Be((1, 0L));
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static async Task<T> GetAsync<T>(RunningHost running, string url)
    {
        using var response = await running.Client.GetAsync(url, Cancel);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Cancel));
        return (await response.Content.ReadFromJsonAsync<T>(StratosJson.Options, Cancel))!;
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

    private static async Task<Guid> AddFilmAsync(IMediaItemRepository items, Guid libraryId, Guid rootId, string title, int year)
    {
        var item = MediaItem.Create(
            Guid.CreateVersion7(), libraryId, ItemKind.Movie, title, _now, year: year, rootId: rootId, path: title.Replace(' ', '_') + ".mkv").Value;
        (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        return item.Id;
    }
}
