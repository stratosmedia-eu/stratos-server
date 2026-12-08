// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Items;
using Stratos.Core.Items.Texts;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Items;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>Exercises similar items through the native and Jellyfin-compatible ports.</summary>
public sealed class SimilarItemEndpointTests
{
    private const string GuestEmail = "guest@example.test";
    private const string GuestPassword = "Plava-Kruska-2026!";
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies the same ranked visible cards, response shapes and limits on both APIs.</summary>
    [Fact]
    public async Task Similar_RestrictedProfile_ReturnsRankedCardsOnBothApis()
    {
        await using var host = await CompatBrowseTests.CompatHost.StartAsync();
        await using var scope = host.Running.App.Services.CreateAsyncScope();
        var items = scope.ServiceProvider.GetRequiredService<IMediaItemRepository>();
        var texts = scope.ServiceProvider.GetRequiredService<IItemTextStore>();
        await texts.SetAsync(new ItemTexts(host.Heat.Id, null, null, null, null, ["Drama", "Mystery", "Crime"], "test", DateTimeOffset.UnixEpoch), Cancel);
        await texts.SetAsync(new ItemTexts(host.Arrival.Id, null, null, null, null, ["Drama", "Mystery"], "test", DateTimeOffset.UnixEpoch), Cancel);
        await texts.SetAsync(new ItemTexts(host.Show.Id, null, null, null, null, ["Drama", "Mystery", "Crime"], "test", DateTimeOffset.UnixEpoch), Cancel);
        for (var index = 0; index < 51; index++)
        {
            var item = MediaItem.Create(Guid.CreateVersion7(), host.Films.Id, ItemKind.Movie, $"Candidate {index}", DateTimeOffset.UnixEpoch).Value;
            (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
            await texts.SetAsync(new ItemTexts(item.Id, null, null, null, null, ["Drama"], "test", DateTimeOffset.UnixEpoch), Cancel);
        }

        await host.CreateGuestAsync();
        await host.GrantAsync(host.Films);
        var compatToken = await host.TokenAsync(GuestEmail, GuestPassword);
        var signIn = new SignInRequest(GuestEmail, GuestPassword, new DeviceInfoDto(Guid.CreateVersion7(), "Test", "Stratos tests", "1.0"));
        using var signedIn = await host.Running.Client.PostAsJsonAsync("/api/v1/auth/sign-in", signIn, StratosJson.Options, Cancel);
        signedIn.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokens = await signedIn.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel);
        Assert.NotNull(tokens);
        var bearer = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);

        var nativePath = $"/api/v1/items/{host.Heat.Id}/similar";
        using var nativeDefaultResponse = await NativeAsync(host.Running.Client, nativePath, bearer);
        var nativeDefault = await nativeDefaultResponse.Content.ReadFromJsonAsync<MediaItemSummaryDto[]>(StratosJson.Options, Cancel);
        Assert.NotNull(nativeDefault);
        nativeDefault.Should().HaveCount(12);
        nativeDefault[0].Id.Should().Be(host.Arrival.Id);
        nativeDefault.Select(item => item.Id).Should().NotContain(host.Show.Id);

        foreach (var route in new[] { "Items", "Movies", "Shows" })
        {
            var page = await host.GetJsonAsync($"/{route}/{host.Heat.Id:N}/Similar", compatToken);
            page.GetProperty("Items").EnumerateArray().Select(item => item.GetProperty("Id").GetString()).Should()
                .Equal(nativeDefault.Select(item => item.Id.ToString("N")));
            page.GetProperty("StartIndex").GetInt32().Should().Be(0);
            page.GetProperty("TotalRecordCount").GetInt32().Should().Be(12);
        }

        using var nativeMaxResponse = await NativeAsync(host.Running.Client, nativePath + "?limit=50", bearer);
        var nativeMax = await nativeMaxResponse.Content.ReadFromJsonAsync<MediaItemSummaryDto[]>(StratosJson.Options, Cancel);
        Assert.NotNull(nativeMax);
        nativeMax.Should().HaveCount(50);
        using var invalidLimit = await NativeAsync(host.Running.Client, nativePath + "?limit=51", bearer);
        invalidLimit.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var compatCapped = await host.GetJsonAsync($"/Items/{host.Heat.Id:N}/Similar?Limit=100", compatToken);
        compatCapped.GetProperty("Items").GetArrayLength().Should().Be(50);

        var library = await host.GetJsonAsync($"/Items/{host.Films.Id:N}/Similar", compatToken);
        library.GetProperty("Items").GetArrayLength().Should().Be(0);
        library.GetProperty("TotalRecordCount").GetInt32().Should().Be(0);

        using var hiddenNative = await NativeAsync(host.Running.Client, $"/api/v1/items/{host.Show.Id}/similar", bearer);
        using var hiddenCompat = await host.GetAsync($"/Shows/{host.Show.Id:N}/Similar", compatToken);
        hiddenNative.StatusCode.Should().Be(HttpStatusCode.NotFound);
        hiddenCompat.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static async Task<HttpResponseMessage> NativeAsync(HttpClient client, string path, AuthenticationHeaderValue bearer)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = bearer;
        return await client.SendAsync(request, Cancel);
    }
}
