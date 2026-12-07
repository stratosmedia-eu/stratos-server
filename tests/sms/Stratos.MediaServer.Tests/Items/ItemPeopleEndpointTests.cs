// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Items.Texts;
using Stratos.Core.People;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Items;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Plugins;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Items;

/// <summary>The people of an item (VID-07) in the item detail and the picture route, in the real host.</summary>
public sealed class ItemPeopleEndpointTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private readonly string _media = Path.Combine(Path.GetTempPath(), $"stratos-people-media-{Guid.NewGuid():N}");

    /// <summary>Creates the folder with one film.</summary>
    public ItemPeopleEndpointTests()
    {
        Directory.CreateDirectory(_media);
        File.WriteAllText(Path.Combine(_media, "Arrival (2016).mkv"), "not really a video");
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_media))
        {
            Directory.Delete(_media, recursive: true);
        }
    }

    /// <summary>Verifies that the detail lists the people in order with a picture path only for those who have a picture (never the source's address), and that the picture route answers 404 for a person without one and for an unknown place.</summary>
    [Fact]
    public async Task Detail_ItemWithPeople_ListsThemAndHidesTheSourceAddress()
    {
        // Arrange
        using var host = TestHost.Create([new VideoPlugin()]);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var item = await ScanAsync(running);
        await running.App.Services.GetRequiredService<IItemPeopleStore>().ReplaceAsync(
            item,
            [
                new ItemPerson(item, 0, PersonKind.Actor, "Amy Example", "Louise", 1, "https://image.example/amy.jpg"),
                new ItemPerson(item, 1, PersonKind.Actor, "No Picture", null, null, null),
                new ItemPerson(item, 2, PersonKind.Director, "Denis Example", null, 2, null),
            ],
            Cancel);

        // Act
        var detail = await running.Client.GetFromJsonAsync<MediaItemDetailDto>($"/api/v1/items/{item}", StratosJson.Options, Cancel);
        var text = await running.Client.GetStringAsync($"/api/v1/items/{item}", Cancel);
        using var withoutPicture = await running.Client.GetAsync($"/api/v1/items/{item}/people/1/image", Cancel);
        using var unknownPlace = await running.Client.GetAsync($"/api/v1/items/{item}/people/9/image", Cancel);
        using var unknownItem = await running.Client.GetAsync($"/api/v1/items/{Guid.CreateVersion7()}/people/0/image", Cancel);

        // Assert
        detail!.People.Select(person => (person.Name, person.Kind, person.Order, person.Role, person.ImageUrl)).Should().Equal(
            ("Amy Example", PersonKind.Actor, 0, "Louise", $"/api/v1/items/{item}/people/0/image"),
            ("No Picture", PersonKind.Actor, 1, null, null),
            ("Denis Example", PersonKind.Director, 2, null, null));
        text.Should().NotContain("image.example").And.Contain("\"kind\":\"director\"");
        withoutPicture.StatusCode.Should().Be(HttpStatusCode.NotFound);
        unknownPlace.StatusCode.Should().Be(HttpStatusCode.NotFound);
        unknownItem.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies that the detail carries stored overview, tagline, original title, rating and genres, and that an item without texts omits them (VID-07, GAPS #91).</summary>
    [Fact]
    public async Task Detail_ItemWithTexts_ShowsOverviewAndGenres()
    {
        // Arrange
        using var host = TestHost.Create([new VideoPlugin()]);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var item = await ScanAsync(running);
        var before = await running.Client.GetStringAsync($"/api/v1/items/{item}", Cancel);
        await running.App.Services.GetRequiredService<IItemTextStore>().SetAsync(
            new ItemTexts(item, "A plot.", "One choice changes everything.", "Premier contact", 7.9, ["Drama", "Sci-Fi"], "local", new DateTimeOffset(2026, 10, 23, 9, 0, 0, TimeSpan.Zero)),
            Cancel);

        // Act
        var detail = await running.Client.GetFromJsonAsync<MediaItemDetailDto>($"/api/v1/items/{item}", StratosJson.Options, Cancel);

        // Assert
        before.Should().NotContain("overview").And.NotContain("genres\":[\"");
        detail!.Overview.Should().Be("A plot.");
        detail.Tagline.Should().Be("One choice changes everything.");
        detail.OriginalTitle.Should().Be("Premier contact");
        detail.CommunityRating.Should().Be(7.9);
        detail.Genres.Should().Equal("Drama", "Sci-Fi");
    }

    /// <summary>Verifies that a profile's star rating shows on the detail as <c>myRating</c>, that removing it clears the field, and that the route is in the real host (VID-08.5a).</summary>
    [Fact]
    public async Task Rate_ValidStars_ShowsOnDetailUntilRemoved()
    {
        // Arrange
        using var host = TestHost.Create([new VideoPlugin()]);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var item = await ScanAsync(running);

        // Act
        using var rated = await running.Client.PutAsJsonAsync($"/api/v1/items/{item}/rating", new ItemRatingRequest(3.5), StratosJson.Options, Cancel);
        var withRating = await running.Client.GetFromJsonAsync<MediaItemDetailDto>($"/api/v1/items/{item}", StratosJson.Options, Cancel);
        using var removed = await running.Client.DeleteAsync($"/api/v1/items/{item}/rating", Cancel);
        var withoutRating = await running.Client.GetFromJsonAsync<MediaItemDetailDto>($"/api/v1/items/{item}", StratosJson.Options, Cancel);

        // Assert
        rated.StatusCode.Should().Be(HttpStatusCode.NoContent);
        withRating!.MyRating.Should().Be(3.5);
        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        withoutRating!.MyRating.Should().BeNull();
    }

    /// <summary>Verifies that stars off the half-step scale are a 400 and an item the profile may not see is a 404 (VID-08.5a).</summary>
    [Fact]
    public async Task Rate_StarsOffTheScaleOrUnknownItem_IsRefused()
    {
        // Arrange
        using var host = TestHost.Create([new VideoPlugin()]);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var item = await ScanAsync(running);

        // Act
        using var offScale = await running.Client.PutAsJsonAsync($"/api/v1/items/{item}/rating", new ItemRatingRequest(5.25), StratosJson.Options, Cancel);
        using var unknown = await running.Client.PutAsJsonAsync($"/api/v1/items/{Guid.CreateVersion7()}/rating", new ItemRatingRequest(4), StratosJson.Options, Cancel);

        // Assert
        offScale.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private async Task<Guid> ScanAsync(RunningHost running)
    {
        using var created = await running.Client.PostAsJsonAsync(
            "/api/v1/libraries",
            new CreateLibraryRequest("Filmovi", MediaType.Video, [new LibraryRootDto(StorageKind.Local, _media)], Stratos.Sdk.Libraries.LibraryContent.Films),
            StratosJson.Options,
            Cancel);
        var library = (await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
        (await running.Client.PostAsync($"/api/v1/libraries/{library.Id}/scan", null, Cancel)).EnsureSuccessStatusCode();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(Timeout);
        while (true)
        {
            var page = (await running.Client.GetFromJsonAsync<PagedResult<MediaItemSummaryDto>>($"/api/v1/libraries/{library.Id}/items", StratosJson.Options, timeout.Token))!;
            if (page.Items.Count > 0)
            {
                return page.Items[0].Id;
            }

            await Task.Delay(25, timeout.Token);
        }
    }

    /// <summary>A Video domain provider that takes every <c>.mkv</c> file as a movie.</summary>
    private sealed class VideoPlugin : IStratosPlugin
    {
        public PluginDescriptor Descriptor { get; } = new("people_endpoint_test", "People endpoint test", "1.0.0", PluginKind.DomainProvider, MediaType.Video);

        public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        {
            services.AddSingleton<IMediaScanner, Scanner>();
            services.AddSingleton<IItemResolver, Resolver>();
        }

        private sealed class Scanner : IMediaScanner
        {
            public MediaType MediaType => MediaType.Video;

            public ValueTask<ScanDecision> InspectAsync(ScanEntry entry, CancellationToken cancellationToken = default) =>
                ValueTask.FromResult(entry.IsDirectory ? ScanDecision.Descend : entry.Name.EndsWith(".mkv", StringComparison.Ordinal) ? ScanDecision.Resolve : ScanDecision.Skip);
        }

        private sealed class Resolver : IItemResolver
        {
            public MediaType MediaType => MediaType.Video;

            public ValueTask<ItemResolution?> ResolveAsync(ScanEntry entry, CancellationToken cancellationToken = default) =>
                ValueTask.FromResult<ItemResolution?>(new ItemResolution(new ItemIdentity(ItemKind.Movie, Path.GetFileNameWithoutExtension(entry.Name))));
        }
    }
}
