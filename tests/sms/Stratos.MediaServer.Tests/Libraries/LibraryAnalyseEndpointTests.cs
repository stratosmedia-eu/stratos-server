// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Plugin.Abstractions;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Plugins;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Libraries;

/// <summary><c>POST /api/v1/libraries/{id}/analyse</c> (GAPS #58) in the real host.</summary>
public sealed class LibraryAnalyseEndpointTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-analyse-endpoint-{Guid.NewGuid():N}");

    /// <summary>Creates the folder the library reads.</summary>
    public LibraryAnalyseEndpointTests() => Directory.CreateDirectory(_folder);

    private sealed record AnalyseBody(string[] Kinds);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies that a server admin gets 202 with the kinds that will run, and 400 for an unknown kind.</summary>
    [Fact]
    public async Task Analyse_AsAdmin_AcceptsKnownKindsAndRefusesUnknownOnes()
    {
        // Arrange
        using var host = TestHost.Create([new VideoPlugin()]);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var library = await CreateLibraryAsync(running);

        // Act
        using var accepted = await running.Client.PostAsJsonAsync($"/api/v1/libraries/{library.Id}/analyse", new AnalyseBody(["trickplay"]), StratosJson.Options, Cancel);
        using var withoutBody = await running.Client.PostAsync($"/api/v1/libraries/{library.Id}/analyse", null, Cancel);
        using var unknown = await running.Client.PostAsJsonAsync($"/api/v1/libraries/{library.Id}/analyse", new AnalyseBody(["nope"]), StratosJson.Options, Cancel);

        // Assert
        accepted.StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await accepted.Content.ReadAsStringAsync(Cancel)).Should().Contain("trickplay");
        withoutBody.StatusCode.Should().Be(HttpStatusCode.Accepted);
        unknown.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await unknown.Content.ReadAsStringAsync(Cancel)).Should().Contain("analysis.kindUnknown");
    }

    /// <summary>Verifies that an unknown library is a 404 and a request without a token a 401.</summary>
    [Fact]
    public async Task Analyse_UnknownLibraryOrNoToken_IsRefused()
    {
        // Arrange
        using var host = TestHost.Create([new VideoPlugin()]);
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var id = Guid.CreateVersion7();

        // Act
        using var missing = await running.Client.PostAsync($"/api/v1/libraries/{id}/analyse", null, Cancel);
        using var anonymous = await running.NewClient().PostAsync($"/api/v1/libraries/{id}/analyse", null, Cancel);

        // Assert
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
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

    /// <summary>A Video domain provider, so that a video library can be created.</summary>
    private sealed class VideoPlugin : IStratosPlugin
    {
        public PluginDescriptor Descriptor { get; } = new("analyse_endpoint_test", "Analyse endpoint test", "1.0.0", PluginKind.DomainProvider, MediaType.Video);

        public void ConfigureServices(IServiceCollection services, IConfiguration configuration) =>
            services.AddSingleton<IMediaScanner, Scanner>();

        private sealed class Scanner : IMediaScanner
        {
            public MediaType MediaType => MediaType.Video;

            public ValueTask<ScanDecision> InspectAsync(ScanEntry entry, CancellationToken cancellationToken = default) =>
                ValueTask.FromResult(ScanDecision.Skip);
        }
    }
}
