// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.People;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Plugin.Abstractions;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Items;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.People;

/// <summary>The person page routes (VID-08.2c) in the real host: a person nobody the profile may see is a 404, and paging is checked.</summary>
public sealed class PersonEndpointTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that an unknown person is a 404 for the person page and for the filmography.</summary>
    [Fact]
    public async Task Person_UnknownPerson_IsNotFound()
    {
        // Arrange
        using var host = TestHost.Create(Array.Empty<IStratosPlugin>());
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var unknown = Guid.CreateVersion7();

        // Act
        using var page = await running.Client.GetAsync($"/api/v1/people/{unknown}", Cancel);
        using var credits = await running.Client.GetAsync($"/api/v1/people/{unknown}/credits", Cancel);

        // Assert
        page.StatusCode.Should().Be(HttpStatusCode.NotFound);
        credits.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies that the IDs on a visible title open the same people and their filmography without exposing hidden credits.</summary>
    [Fact]
    public async Task PersonIds_VisibleItemDetails_OpenPersonAndFilmography()
    {
        using var host = TestHost.Create(Array.Empty<IStratosPlugin>());
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        await using var scope = running.App.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var now = new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
        var root = LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Local, Path.Combine(host.DataDir, "films")).Value;
        var library = Library.Create(Guid.CreateVersion7(), "Films", MediaType.Video, [root], "stratos.plugin.video", now, content: LibraryContent.Films).Value;
        (await services.GetRequiredService<ILibraryRepository>().AddAsync(library, Cancel)).IsSuccess.Should().BeTrue();
        var item = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Movie, "Cast fixture", now).Value;
        (await services.GetRequiredService<IMediaItemRepository>().AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        await services.GetRequiredService<IItemPeopleStore>().ReplaceAsync(item.Id,
            [new ItemPerson(item.Id, 0, PersonKind.Actor, "Actor Example", "Lead", 101, "https://image.example/actor.jpg"),
             new ItemPerson(item.Id, 1, PersonKind.Director, "Director Example", null, null, null)], Cancel);

        var itemPath = $"/api/v1/items/{item.Id}";
        var detail = await running.Client.GetFromJsonAsync<MediaItemDetailDto>(itemPath, StratosJson.Options, Cancel);
        Assert.NotNull(detail);
        detail.People.Select(person => person.Name).Should().Equal("Actor Example", "Director Example");
        detail.People.Select(person => person.Id).Should().OnlyHaveUniqueItems();
        foreach (var credit in detail.People)
        {
            var id = credit.Id.GetValueOrDefault();
            id.Should().NotBeEmpty();
            var page = await running.Client.GetFromJsonAsync<PersonDetailDto>($"/api/v1/people/{id}", StratosJson.Options, Cancel);
            Assert.NotNull(page);
            (page.Id, page.Name).Should().Be((id, credit.Name));
            var credits = await running.Client.GetFromJsonAsync<PagedResult<PersonCreditDto>>($"/api/v1/people/{id}/credits", StratosJson.Options, Cancel);
            Assert.NotNull(credits);
            credits.Items.Should().ContainSingle().Which.ItemId.Should().Be(item.Id);
        }

        var actorId = detail.People[0].Id.GetValueOrDefault();
        var search = await running.Client.GetFromJsonAsync<PagedResult<MediaItemSummaryDto>>("/api/v1/search?q=Actor", StratosJson.Options, Cancel);
        Assert.NotNull(search);
        search.Items.Select(hit => (hit.Kind, hit.Id)).Should().Equal((ItemKind.Movie, item.Id), (ItemKind.Person, actorId));
        search.Items[1].Images.Should().ContainSingle().Which.Url.Should().Be($"/api/v1/items/{item.Id}/people/0/image");
        var pageTwo = await running.Client.GetFromJsonAsync<PagedResult<MediaItemSummaryDto>>("/api/v1/search?q=Actor&pageSize=1&page=2", StratosJson.Options, Cancel);
        Assert.NotNull(pageTwo);
        pageTwo.TotalItems.Should().Be(2);
        pageTwo.Items.Should().ContainSingle().Which.Id.Should().Be(actorId);
        var onlyPeople = await running.Client.GetFromJsonAsync<PagedResult<MediaItemSummaryDto>>("/api/v1/search?q=Actor&type=person", StratosJson.Options, Cancel);
        Assert.NotNull(onlyPeople);
        onlyPeople.Items.Should().ContainSingle().Which.Id.Should().Be(actorId);
        var matches = await running.Client.GetFromJsonAsync<PagedResult<MediaItemSummaryDto>>($"/api/v1/items?personId={actorId}", StratosJson.Options, Cancel);
        Assert.NotNull(matches);
        matches.Items.Should().ContainSingle().Which.Id.Should().Be(item.Id);

        const string guestEmail = "person-guest@example.test";
        const string guestPassword = "Plava-Kruska-2026!";
        var created = await services.GetRequiredService<CreateAccountHandler>().HandleAsync(new CreateAccountRequest(guestEmail, guestPassword, "Guest"), Cancel);
        created.IsSuccess.Should().BeTrue();
        var login = new SignInRequest(guestEmail, guestPassword, new DeviceInfoDto(Guid.CreateVersion7(), "Test", "Stratos tests", "1.0"));
        using var signedIn = await running.Client.PostAsJsonAsync("/api/v1/auth/sign-in", login, StratosJson.Options, Cancel);
        signedIn.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokens = await signedIn.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel);
        Assert.NotNull(tokens);
        running.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        var personPath = $"/api/v1/people/{detail.People[0].Id}";
        using var hiddenItem = await running.Client.GetAsync(itemPath, Cancel);
        using var hiddenPerson = await running.Client.GetAsync(personPath, Cancel);
        using var hiddenCredits = await running.Client.GetAsync(personPath + "/credits", Cancel);
        hiddenItem.StatusCode.Should().Be(HttpStatusCode.NotFound);
        hiddenPerson.StatusCode.Should().Be(HttpStatusCode.NotFound);
        hiddenCredits.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var hiddenSearch = await running.Client.GetFromJsonAsync<PagedResult<MediaItemSummaryDto>>("/api/v1/search?q=Actor", StratosJson.Options, Cancel);
        Assert.NotNull(hiddenSearch);
        hiddenSearch.TotalItems.Should().Be(0);
        var hiddenFiltered = await running.Client.GetFromJsonAsync<PagedResult<MediaItemSummaryDto>>($"/api/v1/items?personId={actorId}", StratosJson.Options, Cancel);
        Assert.NotNull(hiddenFiltered);
        hiddenFiltered.TotalItems.Should().Be(0);
    }

    /// <summary>Verifies that a page size above the maximum is a 400 for the filmography.</summary>
    [Fact]
    public async Task Credits_PageSizeAboveTheMaximum_IsBadRequest()
    {
        // Arrange
        using var host = TestHost.Create(Array.Empty<IStratosPlugin>());
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);

        // Act
        using var response = await running.Client.GetAsync($"/api/v1/people/{Guid.CreateVersion7()}/credits?pageSize=500", Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
