// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Items;
using Stratos.Sdk.Playback;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Streaming;

/// <summary><c>GET /api/v1/items/{id}/quality-options</c> end to end (UI-IMPL-06, owner O-5).</summary>
public sealed class QualityOptionsEndpointTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-quality-tests-{Guid.NewGuid():N}");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies a probed 1080p file: auto first, then the tiers up to the picture, highest first.</summary>
    [Fact]
    public async Task QualityOptions_ProbedFile_ListsAutoAndTheReachableTiers()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        MediaStream[] streams =
        [
            MediaStream.Create(0, MediaStreamKind.Video, "h264", width: 1920, height: 1080, level: 41, bitDepth: 8, frameRate: 23.976, hdr: HdrFormat.Sdr, isDefault: true).Value,
            MediaStream.Create(1, MediaStreamKind.Audio, "aac", channels: 6, isDefault: true, language: "en").Value,
        ];
        (await world.Services.GetRequiredService<IMediaItemRepository>().ReplaceStreamsAsync(world.LocalFilm.Id, streams, Cancel)).IsSuccess.Should().BeTrue();

        // Act
        using var response = await world.Client.GetAsync($"/api/v1/items/{world.LocalFilm.Id}/quality-options", Cancel);
        var body = (await response.Content.ReadFromJsonAsync<QualityOptionsResponse>(StratosJson.Options, Cancel))!;

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.Options[0].Name.Should().Be("auto");
        body.Options.Select(option => option.Name).Should().Contain(["1080p", "720p", "480p", "360p"]);
        body.Options.Where(option => option.Kind == QualityOptionKind.Cap).Select(option => option.MaxBitrate)
            .Should().BeInDescendingOrder();
    }

    /// <summary>Verifies an unknown item is a 404 Problem Details, like the other item routes.</summary>
    [Fact]
    public async Task QualityOptions_UnknownItem_IsNotFound()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);

        // Act
        using var response = await world.Client.GetAsync($"/api/v1/items/{Guid.CreateVersion7()}/quality-options", Cancel);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
