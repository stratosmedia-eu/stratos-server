// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Photos;
using Stratos.Sdk.Plugins;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Photos;

/// <summary>Tests the Photos plugin in the running server (PHOTO-01): off unless turned on, and its API when on.</summary>
public sealed class PhotoApiTests : IDisposable
{
    private readonly List<string> _folders = [];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var folder in _folders.Where(Directory.Exists))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Verifies that a server with no configuration lists Photos as disabled, maps no photo route, and refuses photo libraries.</summary>
    [Fact]
    public async Task DefaultServer_PhotosOff_NoRoutesNoLibraries()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);

        // Act
        var plugins = await running.Client.GetFromJsonAsync<IReadOnlyList<PluginDto>>("/api/v1/plugins", StratosJson.Options, Cancel);
        using var timeline = await running.Client.GetAsync("/api/v1/photos/timeline", Cancel);
        using var created = await running.Client.PostAsJsonAsync("/api/v1/libraries", new CreateLibraryRequest("Fotografije", MediaType.Photo, [new LibraryRootDto(StorageKind.Local, Folder())]), StratosJson.Options, Cancel);

        // Assert
        plugins.Should().ContainSingle(plugin => plugin.Id == "photos").Which.State.Should().Be(PluginState.Disabled);
        timeline.StatusCode.Should().Be(HttpStatusCode.NotFound);
        created.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    /// <summary>Verifies that a server that turns Photos on creates photo libraries and answers the timeline and albums (empty here).</summary>
    [Fact]
    public async Task PhotosOn_LibraryAndApi_Work()
    {
        // Arrange
        using var host = TestHost.Create("--Plugins:photos:Enabled=true");
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);

        // Act
        using var created = await running.Client.PostAsJsonAsync("/api/v1/libraries", new CreateLibraryRequest("Fotografije", MediaType.Photo, [new LibraryRootDto(StorageKind.Local, Folder())]), StratosJson.Options, Cancel);
        var timeline = await running.Client.GetFromJsonAsync<PagedResult<PhotoDto>>("/api/v1/photos/timeline?pageSize=50", StratosJson.Options, Cancel);
        var albums = await running.Client.GetFromJsonAsync<IReadOnlyList<PhotoAlbumDto>>("/api/v1/photos/albums", StratosJson.Options, Cancel);
        using var badPage = await running.Client.GetAsync("/api/v1/photos/timeline?pageSize=1000", Cancel);

        // Assert
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        timeline.Should().NotBeNull();
        timeline?.Items.Should().BeEmpty();
        timeline?.TotalItems.Should().Be(0);
        albums.Should().BeEmpty();
        badPage.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private string Folder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "stratos-tests", Guid.CreateVersion7().ToString("N"));
        Directory.CreateDirectory(folder);
        _folders.Add(folder);
        return folder;
    }
}
