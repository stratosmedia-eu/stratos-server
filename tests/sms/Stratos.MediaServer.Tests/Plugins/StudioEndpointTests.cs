// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Collections;
using Stratos.Core.Items;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Collections;
using Stratos.Sdk.Items;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>Tests studio listings and filters on the native and Jellyfin-compatible ports.</summary>
public sealed class StudioEndpointTests
{
    private const string GuestEmail = "guest@example.test";
    private const string GuestPassword = "Plava-Kruska-2026!";
    private const string AtlasId = "baf67a9a08bee403d2d41fbfd1a976db";
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies profile counts, native paging, compatible IDs and OR filters on visible items.</summary>
    [Fact]
    public async Task Studios_RestrictedProfile_PagesVisibleCountsAndAcceptsStudioNamesAndIds()
    {
        await using var host = await CompatBrowseTests.CompatHost.StartAsync();
        await using var scope = host.Running.App.Services.CreateAsyncScope();
        var items = scope.ServiceProvider.GetRequiredService<IMediaItemRepository>();
        var first = await AddTitleAsync(host.Films.Id, ItemKind.Movie, "Studio Match One", "Atlas Studio", "Bowery");
        var second = await AddTitleAsync(host.Films.Id, ItemKind.Movie, "Studio Match Two", "atlas studio");
        await AddTitleAsync(host.Series.Id, ItemKind.Series, "Hidden Title", "Atlas Studio", "Secret Studio");
        var collection = Collection.Create(Guid.CreateVersion7(), null, "Studio Test", null, null, CollectionOrder.Manual, null, DateTimeOffset.UnixEpoch).Value;
        collection.AddItems([host.Heat.Id, first.Id, second.Id], null, isAutomatic: false, DateTimeOffset.UnixEpoch).IsSuccess.Should().BeTrue();
        await scope.ServiceProvider.GetRequiredService<ICollectionRepository>().AddAsync(collection, Cancel);

        await host.CreateGuestAsync();
        await host.GrantAsync(host.Films);
        var token = await host.TokenAsync(GuestEmail, GuestPassword);
        var signIn = new SignInRequest(GuestEmail, GuestPassword, new DeviceInfoDto(Guid.CreateVersion7(), "Test", "Stratos tests", "1.0"));
        using var signedIn = await host.Running.Client.PostAsJsonAsync("/api/v1/auth/sign-in", signIn, StratosJson.Options, Cancel);
        signedIn.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokens = await signedIn.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel);
        Assert.NotNull(tokens);
        var bearer = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);

        var nativePath = $"/api/v1/studios?libraryId={host.Films.Id}&type=movie";
        using var nativeFirstResponse = await NativeAsync(host.Running.Client, nativePath + "&pageSize=1", bearer);
        nativeFirstResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var nativeFirst = await nativeFirstResponse.Content.ReadFromJsonAsync<PagedResult<ItemStudioDto>>(StratosJson.Options, Cancel);
        Assert.NotNull(nativeFirst);
        nativeFirst.Items.Should().Equal(new ItemStudioDto("Atlas Studio", 2));
        nativeFirst.TotalItems.Should().Be(2);
        using var nativeSecondResponse = await NativeAsync(host.Running.Client, nativePath + "&pageSize=1&page=2", bearer);
        var nativeSecond = await nativeSecondResponse.Content.ReadFromJsonAsync<PagedResult<ItemStudioDto>>(StratosJson.Options, Cancel);
        Assert.NotNull(nativeSecond);
        nativeSecond.Items.Should().Equal(new ItemStudioDto("Bowery", 1));

        using var hiddenLibrary = await NativeAsync(host.Running.Client, $"/api/v1/studios?libraryId={host.Series.Id}", bearer);
        hiddenLibrary.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var nativeFiltered = await NativeAsync(host.Running.Client, "/api/v1/items?studio=ATLAS%20STUDIO,Unknown&recursive=true", bearer);
        var filtered = await nativeFiltered.Content.ReadFromJsonAsync<PagedResult<MediaItemSummaryDto>>(StratosJson.Options, Cancel);
        Assert.NotNull(filtered);
        filtered.Items.Select(item => item.Id).Should().Equal(first.Id, second.Id);

        var compat = await host.GetJsonAsync($"/Studios?ParentId={host.Films.Id:N}&IncludeItemTypes=Movie", token);
        var studio = compat.GetProperty("Items").EnumerateArray().First();
        studio.GetProperty("Name").GetString().Should().Be("Atlas Studio");
        studio.GetProperty("Type").GetString().Should().Be("Studio");
        studio.GetProperty("ChildCount").GetInt32().Should().Be(2);
        studio.GetProperty("Id").GetString().Should().Be(AtlasId);
        compat.GetProperty("Items").GetArrayLength().Should().Be(2);
        compat.GetProperty("TotalRecordCount").GetInt32().Should().Be(2);
        var compatPage = await host.GetJsonAsync("/Studios?StartIndex=1&Limit=1&EnableTotalRecordCount=false", token);
        compatPage.GetProperty("StartIndex").GetInt32().Should().Be(1);
        compatPage.GetProperty("TotalRecordCount").GetInt32().Should().Be(0);
        compatPage.GetProperty("Items").EnumerateArray().Select(item => item.GetProperty("Name").GetString()).Should().Equal("Bowery");

        var byId = await host.GetJsonAsync($"/Items?StudioIds={AtlasId}&Studios=Missing&IncludeItemTypes=Movie", token);
        byId.GetProperty("Items").EnumerateArray().Select(item => item.GetProperty("Id").GetString())
            .Should().Equal(first.Id.ToString("N"), second.Id.ToString("N"));
        var byName = await host.GetJsonAsync("/Items?Studios=BOWERY%7CSecret%20Studio", token);
        byName.GetProperty("Items").EnumerateArray().Select(item => item.GetProperty("Id").GetString()).Should().Equal(first.Id.ToString("N"));
        var invalidId = await host.GetJsonAsync($"/Items?StudioIds={Guid.CreateVersion7():N}", token);
        invalidId.GetProperty("Items").GetArrayLength().Should().Be(0);
        var members = await host.GetJsonAsync($"/Items?ParentId={collection.Id:N}&Studios=BOWERY&Limit=1", token);
        members.GetProperty("Items").EnumerateArray().Select(item => item.GetProperty("Id").GetString()).Should().Equal(first.Id.ToString("N"));
        members.GetProperty("TotalRecordCount").GetInt32().Should().Be(1);

        async Task<MediaItem> AddTitleAsync(Guid libraryId, ItemKind kind, string title, params string[] studios)
        {
            var details = MediaItemDetails.Create(studios: studios).Value;
            var item = MediaItem.Create(Guid.CreateVersion7(), libraryId, kind, title, DateTimeOffset.UnixEpoch, details: details).Value;
            (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
            return item;
        }
    }

    private static async Task<HttpResponseMessage> NativeAsync(HttpClient client, string path, AuthenticationHeaderValue bearer)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = bearer;
        return await client.SendAsync(request, Cancel);
    }
}
