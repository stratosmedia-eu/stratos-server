// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Stratos.MediaServer.Tests.Streaming;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Collections;
using Stratos.Sdk.Errors;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Collections;

/// <summary>
/// Tests <c>/api/v1/collections</c> (COLL-01) on a started host: server collections for server admins, profile
/// collections private to their profile, and the visibility filter on every answer (DECISIONS.md D-13). The database
/// contracts (CollectionRepositoryContract, CollectionQueriesContract) cover the SQL on both providers.
/// </summary>
public sealed class CollectionApiTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-collection-tests-{Guid.NewGuid():N}");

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
    /// Verifies a server collection: the admin makes it with two films of two libraries; a profile that may see none of them
    /// gets 404 and does not find it in its list; once its account may see one library, it sees the collection with that
    /// one film, and may not change it (403).
    /// </summary>
    [Fact]
    public async Task ServerCollection_AdminCreated_VisibleOnlyWithAVisibleTitle()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var guestToken = await world.GuestAsync();
        using var guest = world.WithToken(guestToken);

        // Act: the admin makes it; the guest sees no library.
        using var created = await world.Client.PostAsJsonAsync(
            "/api/v1/collections",
            new CreateCollectionRequest("Alphabet", CollectionOwner.Server, ItemIds: [world.RemoteFilm.Id, world.LocalFilm.Id]),
            StratosJson.Options,
            Cancel);
        var collection = (await created.Content.ReadFromJsonAsync<CollectionDetailDto>(StratosJson.Options, Cancel))!;
        var id = collection.Collection.Id;
        using var hidden = await guest.GetAsync($"/api/v1/collections/{id}", Cancel);
        var hiddenList = await GetAsync<PagedResult<CollectionDto>>(guest, "/api/v1/collections");
        using var hiddenRename = await guest.PutAsJsonAsync($"/api/v1/collections/{id}", new UpdateCollectionRequest("Mine", CollectionOrder.Manual), StratosJson.Options, Cancel);

        // Act: the guest's account may now see the local library.
        var guestAccount = StreamWorld.Claim(guestToken, "sub");
        using var granted = await world.Client.PutAsJsonAsync(
            $"/api/v1/accounts/{guestAccount}/libraries", new SetLibraryAccessRequest(false, [world.LocalLibrary.Id]), StratosJson.Options, Cancel);
        var seen = await GetAsync<CollectionDetailDto>(guest, $"/api/v1/collections/{id}");
        var seenList = await GetAsync<PagedResult<CollectionDto>>(guest, "/api/v1/collections");
        using var forbidden = await guest.DeleteAsync($"/api/v1/collections/{id}", Cancel);
        using var guestServer = await guest.PostAsJsonAsync("/api/v1/collections", new CreateCollectionRequest("Mine", CollectionOwner.Server), StratosJson.Options, Cancel);

        // Assert
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        created.Headers.Location!.ToString().Should().Be($"/api/v1/collections/{id}");
        collection.Collection.Owner.Should().Be(CollectionOwner.Server);
        collection.Collection.Order.Should().Be(CollectionOrder.Release);
        collection.Items.Select(item => item.Id).Should().Equal([world.LocalFilm.Id, world.RemoteFilm.Id], "release order: the year, unknown years last");
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        hiddenList.Items.Should().BeEmpty();
        hiddenRename.StatusCode.Should().Be(HttpStatusCode.NotFound, "a collection the profile cannot see does not exist for it");
        granted.StatusCode.Should().Be(HttpStatusCode.OK);
        seen.Items.Select(item => item.Id).Should().Equal(world.LocalFilm.Id);
        seen.Collection.ItemCount.Should().Be(1);
        seenList.Items.Select(each => each.Id).Should().Equal(id);
        forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ReadCodeAsync(forbidden)).Should().Be("collection.serverAdminOnly");
        guestServer.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    /// <summary>
    /// Verifies a profile collection: private to the profile, titles it may not see cannot be added, and adding, ordering
    /// and removing titles work and answer with the collection as it now is.
    /// </summary>
    [Fact]
    public async Task ProfileCollection_ProfileOwned_PrivateAndEditable()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        using var guest = world.WithToken(await world.GuestAsync());
        var gamma = await world.AddLocalItemAsync("Gamma", "Gamma (2003)/Gamma (2003).mkv");

        // Act
        using var created = await world.Client.PostAsJsonAsync(
            "/api/v1/collections", new CreateCollectionRequest("  Favourites  ", ItemIds: [world.LocalFilm.Id]), StratosJson.Options, Cancel);
        var id = (await created.Content.ReadFromJsonAsync<CollectionDetailDto>(StratosJson.Options, Cancel))!.Collection.Id;
        using var foreign = await guest.GetAsync($"/api/v1/collections/{id}", Cancel);
        using var guestCreated = await guest.PostAsJsonAsync(
            "/api/v1/collections", new CreateCollectionRequest("Gost", ItemIds: [world.LocalFilm.Id]), StratosJson.Options, Cancel);
        using var added = await world.Client.PostAsJsonAsync(
            $"/api/v1/collections/{id}/items", new AddCollectionItemsRequest([gamma.Id, world.RemoteFilm.Id], Index: 0), StratosJson.Options, Cancel);
        using var reordered = await world.Client.PutAsJsonAsync(
            $"/api/v1/collections/{id}/items/order", new ReorderCollectionItemsRequest([world.RemoteFilm.Id]), StratosJson.Options, Cancel);
        using var removed = await world.Client.DeleteAsync($"/api/v1/collections/{id}/items/{gamma.Id}", Cancel);
        using var removedAgain = await world.Client.DeleteAsync($"/api/v1/collections/{id}/items/{gamma.Id}", Cancel);
        using var renamed = await world.Client.PutAsJsonAsync(
            $"/api/v1/collections/{id}", new UpdateCollectionRequest("Najdraži", CollectionOrder.Manual, "Najdrazi", "Za kišne dane."), StratosJson.Options, Cancel);
        using var invalidName = await world.Client.PutAsJsonAsync(
            $"/api/v1/collections/{id}", new UpdateCollectionRequest(" ", CollectionOrder.Manual), StratosJson.Options, Cancel);
        var after = await GetAsync<CollectionDetailDto>(world.Client, $"/api/v1/collections/{id}");
        using var deleted = await world.Client.DeleteAsync($"/api/v1/collections/{id}", Cancel);
        using var gone = await world.Client.GetAsync($"/api/v1/collections/{id}", Cancel);

        // Assert
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        foreign.StatusCode.Should().Be(HttpStatusCode.NotFound, "a profile collection is private to its profile");
        guestCreated.StatusCode.Should().Be(HttpStatusCode.NotFound, "a title the profile may not see does not exist for it");
        (await ReadCodeAsync(guestCreated)).Should().Be("mediaItem.notFound");
        added.StatusCode.Should().Be(HttpStatusCode.OK);
        (await added.Content.ReadFromJsonAsync<CollectionDetailDto>(StratosJson.Options, Cancel))!.Collection.ItemCount.Should().Be(3);
        reordered.StatusCode.Should().Be(HttpStatusCode.OK);
        (await reordered.Content.ReadFromJsonAsync<CollectionDetailDto>(StratosJson.Options, Cancel))!.Items.Select(item => item.Id)
            .Should().Equal([world.RemoteFilm.Id, gamma.Id, world.LocalFilm.Id], "the named title first, the others in the order they had");
        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        removedAgain.StatusCode.Should().Be(HttpStatusCode.NotFound);
        renamed.StatusCode.Should().Be(HttpStatusCode.OK);
        invalidName.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        after.Collection.Name.Should().Be("Najdraži");
        after.Collection.SortName.Should().Be("Najdrazi");
        after.Collection.Overview.Should().Be("Za kišne dane.");
        after.Collection.Owner.Should().Be(CollectionOwner.Profile);
        after.Items.Select(item => item.Id).Should().Equal(world.RemoteFilm.Id, world.LocalFilm.Id);
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        gone.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static async Task<T> GetAsync<T>(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url, Cancel);
        response.StatusCode.Should().Be(HttpStatusCode.OK, url);
        return (await response.Content.ReadFromJsonAsync<T>(StratosJson.Options, Cancel))!;
    }

    private static async Task<string?> ReadCodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ProblemDetailsDto>(StratosJson.Options, Cancel))!.Extensions!["code"].GetString();
}
