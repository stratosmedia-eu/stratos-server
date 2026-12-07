// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Stratos.MediaServer.Tests.Streaming;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Accounts;

/// <summary>The profile's subtitle style (SUB-05.3) on a started host: defaults, a stored choice, and a refused value.</summary>
public sealed class SubtitleStyleEndpointTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-subtitle-style-tests-{Guid.NewGuid():N}");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies the defaults (medium, shadow), that a PUT is read back by the next GET, and that an unknown value is a 400 that changes nothing.</summary>
    [Fact]
    public async Task SubtitleStyle_GetPutGet_DefaultsThenStoredThenValidated()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);

        // Act
        var before = await world.Client.GetFromJsonAsync<SubtitleStyleDto>("/api/v1/accounts/me/subtitle-style", StratosJson.Options, Cancel);
        using var put = await world.Client.PutAsJsonAsync("/api/v1/accounts/me/subtitle-style", new SubtitleStyleDto("large", "contrast"), StratosJson.Options, Cancel);
        var after = await world.Client.GetFromJsonAsync<SubtitleStyleDto>("/api/v1/accounts/me/subtitle-style", StratosJson.Options, Cancel);
        using var bad = await world.Client.PutAsJsonAsync("/api/v1/accounts/me/subtitle-style", new SubtitleStyleDto("huge", "box"), StratosJson.Options, Cancel);
        var unchanged = await world.Client.GetFromJsonAsync<SubtitleStyleDto>("/api/v1/accounts/me/subtitle-style", StratosJson.Options, Cancel);

        // Assert
        before.Should().Be(new SubtitleStyleDto("medium", "shadow"));
        put.StatusCode.Should().Be(HttpStatusCode.OK);
        after.Should().Be(new SubtitleStyleDto("large", "contrast"));
        bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        unchanged.Should().Be(after);
    }
}
