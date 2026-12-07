// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Stratos.Core.Accounts;
using Stratos.MediaServer.Tests.Streaming;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Accounts;

/// <summary>The built-in profile avatars (PROF-09) on a started host: list, pictures, a stored default, and a change.</summary>
public sealed class AvatarEndpointTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-avatar-tests-{Guid.NewGuid():N}");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies that every catalog avatar has both picture sizes in the server, and that the list names them all.</summary>
    [Fact]
    public async Task Avatars_ListAndPictures_CoverTheCatalog()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);

        // Act
        var list = await world.Client.GetFromJsonAsync<AvatarDto[]>("/api/v1/avatars", StratosJson.Options, Cancel);
        using var anonymous = new HttpClient { BaseAddress = world.Client.BaseAddress };
        var statuses = new List<HttpStatusCode>();
        foreach (var id in AvatarCatalog.Ids)
        {
            foreach (var size in new[] { "256", "512" })
            {
                using var response = await anonymous.GetAsync($"/api/v1/avatars/{size}/{id}.webp", Cancel);
                statuses.Add(response.StatusCode);
            }
        }

        using var missing = await anonymous.GetAsync("/api/v1/avatars/256/nope.webp", Cancel);
        using var odd = await anonymous.GetAsync("/api/v1/avatars/999/ringed-ocean.webp", Cancel);

        // Assert
        list!.Select(each => each.Key).Should().Equal(AvatarCatalog.Ids);
        statuses.Should().OnlyContain(status => status == HttpStatusCode.OK);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        odd.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies that the signed-in profile has a stored avatar, changes it, and that an unknown avatar is a 400.</summary>
    [Fact]
    public async Task Avatar_Default_ThenChanged_ShowsInTheAccount()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);
        var before = await world.Client.GetFromJsonAsync<AccountDto>("/api/v1/accounts/me", StratosJson.Options, Cancel);
        var profile = before!.Profiles[0];

        // Act
        using var put = await world.Client.PutAsJsonAsync($"/api/v1/profiles/{profile.Id}/avatar", new SetAvatarRequest("forest-world"), StratosJson.Options, Cancel);
        using var bad = await world.Client.PutAsJsonAsync($"/api/v1/profiles/{profile.Id}/avatar", new SetAvatarRequest("nope"), StratosJson.Options, Cancel);
        var after = await world.Client.GetFromJsonAsync<AccountDto>("/api/v1/accounts/me", StratosJson.Options, Cancel);

        // Assert
        profile.AvatarUrl.Should().StartWith("/api/v1/avatars/256/");
        put.StatusCode.Should().Be(HttpStatusCode.NoContent);
        bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        after!.Profiles[0].AvatarUrl.Should().Be("/api/v1/avatars/256/forest-world.webp");
    }
}
