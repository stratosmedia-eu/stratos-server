// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Plugin.Abstractions;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Plugins;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Storage;

/// <summary>The storage places list (LIB-10) in the real host: an admin sees every root and its place, and nobody else sees it.</summary>
public sealed class StoragePlacesEndpointTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-places-{Guid.NewGuid():N}");

    /// <summary>Creates the folder the library's root points at.</summary>
    public StoragePlacesEndpointTests() => Directory.CreateDirectory(_folder);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies that a library's local root shows as a place with its health and free space to an admin.</summary>
    [Fact]
    public async Task Places_LibraryWithLocalRoot_ShowsThePlaceWithSpace()
    {
        // Arrange
        using var host = TestHost.Create([new VideoDomainPlugin()]);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        using var created = await running.Client.PostAsJsonAsync(
            "/api/v1/libraries",
            new CreateLibraryRequest("Filmovi", MediaType.Video, [new LibraryRootDto(StorageKind.Local, _folder)], LibraryContent.Films),
            StratosJson.Options,
            Cancel);
        created.EnsureSuccessStatusCode();

        // Act
        var places = await running.Client.GetFromJsonAsync<IReadOnlyList<StoragePlaceDto>>("/api/v1/storage/places", StratosJson.Options, Cancel);

        // Assert
        var place = places!.Should().ContainSingle(place => place.Kind == StorageKind.Local && place.Roots.Any(root => root.LibraryName == "Filmovi")).Subject;
        place.Roots.Should().ContainSingle().Which.Should().Match<StorageRootHealthDto>(root => root.Online && root.FreeBytes > 0 && root.TotalBytes > 0);
    }

    /// <summary>Verifies that the places list is a 404 or 401 for a request without a sign-in, so the server names nothing (SEC-08.1).</summary>
    [Fact]
    public async Task Places_WithoutSignIn_IsRefused()
    {
        // Arrange
        using var host = TestHost.Create([new VideoDomainPlugin()]);
        await using var running = await host.StartAsync(cancellationToken: Cancel);

        // Act
        using var response = await running.Client.GetAsync("/api/v1/storage/places", Cancel);

        // Assert
        response.StatusCode.Should().BeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
    }

    /// <summary>A Video domain provider with no scanning, so a library of films can be created in the host.</summary>
    private sealed class VideoDomainPlugin : IStratosPlugin
    {
        public PluginDescriptor Descriptor { get; } = new("storage_places_test", "Storage places test", "1.0.0", PluginKind.DomainProvider, MediaType.Video);

        public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        {
        }
    }
}
