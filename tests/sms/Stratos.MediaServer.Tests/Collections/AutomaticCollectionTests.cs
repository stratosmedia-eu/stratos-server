// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Collections;
using Stratos.Core.Events;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk;
using Stratos.Sdk.Collections;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Collections;

/// <summary>
/// Automatic collections end to end (COLL-02): the library switches through the API, the completed scan creating a server
/// collection from the grouped titles in release order, a rerun changing nothing, and a hand edit being kept. The source is a
/// test source that groups by an identifier the test put on the films; the TMDb source has its own tests.
/// </summary>
public sealed class AutomaticCollectionTests : IDisposable
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-auto-collections-{Guid.NewGuid():N}");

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
    /// Verifies the acceptance: with the switch on, a finished scan of a library with three films of one group and one film of
    /// another makes one collection of the three in release order, a second scan changes nothing, and a title removed by hand
    /// does not come back.
    /// </summary>
    [Fact]
    public async Task CompletedScan_FilmsOfOneGroup_MakeOneCollectionInReleaseOrder()
    {
        // Arrange
        Directory.CreateDirectory(_folder);
        using var host = TestHost.Create();
        host.Builder.Services.AddScoped<ICollectionSource, TestSource>();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var library = await CreateLibraryAsync(running);
        using var switched = await running.Client.PutAsJsonAsync($"/api/v1/libraries/{library.Id}/collection-settings", new LibraryCollectionSettingsDto(true, 2, false), StratosJson.Options, Cancel);
        var items = running.App.Services.GetRequiredService<IMediaItemRepository>();
        var middle = await AddFilmAsync(items, library.Id, "Middle", 2015, "g1");
        var first = await AddFilmAsync(items, library.Id, "First", 2010, "g1");
        var last = await AddFilmAsync(items, library.Id, "Last", 2022, "g1");
        await AddFilmAsync(items, library.Id, "Alone", 2000, "g2");
        await AddFilmAsync(items, library.Id, "Plain", 1999, null);

        // Act
        await CompleteScanAsync(running, library.Id);
        var listed = await GetAsync<PagedResult<CollectionDto>>(running, "/api/v1/collections");
        var collectionId = listed.Items.Single().Id;
        var detail = await GetAsync<CollectionDetailDto>(running, $"/api/v1/collections/{collectionId}");
        await CompleteScanAsync(running, library.Id);
        var again = await GetAsync<PagedResult<CollectionDto>>(running, "/api/v1/collections");
        using var removed = await running.Client.DeleteAsync($"/api/v1/collections/{collectionId}/items/{middle}", Cancel);
        await CompleteScanAsync(running, library.Id);
        var afterEdit = await GetAsync<CollectionDetailDto>(running, $"/api/v1/collections/{collectionId}");
        var settings = await GetAsync<LibraryCollectionSettingsDto>(running, $"/api/v1/libraries/{library.Id}/collection-settings");

        // Assert
        switched.StatusCode.Should().Be(HttpStatusCode.OK);
        settings.Should().Be(new LibraryCollectionSettingsDto(true, 2, false));
        listed.Items.Should().ContainSingle().Which.Name.Should().Be("Test collection g1");
        detail.Collection.Owner.Should().Be(CollectionOwner.Server);
        detail.Items.Select(item => item.Id).Should().Equal(first, middle, last);
        again.Items.Should().ContainSingle("a second scan finds the collection and adds nothing");
        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        afterEdit.Items.Select(item => item.Id).Should().Equal(first, last);
    }

    /// <summary>Verifies that nothing is made while the switch is off, and that a wrong minimum is a 400 with its code and an unknown library a 404.</summary>
    [Fact]
    public async Task AutomaticCollection_SwitchedOffOrBadSettings_MakeNothingAndAreRefused()
    {
        // Arrange
        Directory.CreateDirectory(_folder);
        using var host = TestHost.Create();
        host.Builder.Services.AddScoped<ICollectionSource, TestSource>();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var library = await CreateLibraryAsync(running);
        var items = running.App.Services.GetRequiredService<IMediaItemRepository>();
        await AddFilmAsync(items, library.Id, "One", 2010, "g1");
        await AddFilmAsync(items, library.Id, "Two", 2011, "g1");

        // Act
        var before = await GetAsync<LibraryCollectionSettingsDto>(running, $"/api/v1/libraries/{library.Id}/collection-settings");
        await CompleteScanAsync(running, library.Id);
        var listed = await GetAsync<PagedResult<CollectionDto>>(running, "/api/v1/collections");
        using var tooLow = await running.Client.PutAsJsonAsync($"/api/v1/libraries/{library.Id}/collection-settings", new LibraryCollectionSettingsDto(true, 0, false), StratosJson.Options, Cancel);
        using var unknown = await running.Client.PutAsJsonAsync($"/api/v1/libraries/{Guid.CreateVersion7()}/collection-settings", new LibraryCollectionSettingsDto(true, 2, false), StratosJson.Options, Cancel);

        // Assert
        before.Should().Be(new LibraryCollectionSettingsDto(false, 2, false));
        listed.Items.Should().BeEmpty();
        tooLow.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await tooLow.Content.ReadAsStringAsync(Cancel)).Should().Contain("collection.minTitlesInvalid");
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static async Task CompleteScanAsync(RunningHost running, Guid libraryId)
    {
        await using var scope = running.App.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IEventPublisher>().PublishAsync(new LibraryScanProgressed(libraryId, ScanPhase.Completed, 5, 5, _now), Cancel);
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

    private static async Task<Guid> AddFilmAsync(IMediaItemRepository items, Guid libraryId, string title, int year, string? group)
    {
        var ids = group is null ? ExternalIds.Empty : ExternalIds.Create([KeyValuePair.Create("test_group", group)]).Value;
        var item = MediaItem.Create(Guid.CreateVersion7(), libraryId, ItemKind.Movie, title, _now, year: year, externalIds: ids).Value;
        (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        return item.Id;
    }

    // Groups the films of a library by the test identifier, as the TMDb source does by the collection identifier.
    private sealed class TestSource(ICollectionAutomationStore store) : ICollectionSource
    {
        public string Kind => "testSource";

        public bool Applies(Library library) => true;

        public Task<IReadOnlyList<CollectionGroup>> ListGroupsAsync(Library library, CancellationToken cancellationToken = default) =>
            store.ListExternalIdGroupsAsync(library.Id, "test_group", cancellationToken);

        public Task<CollectionDescription?> DescribeAsync(string key, CancellationToken cancellationToken = default) =>
            Task.FromResult<CollectionDescription?>(new CollectionDescription($"Test collection {key}", null, null, null));
    }
}
