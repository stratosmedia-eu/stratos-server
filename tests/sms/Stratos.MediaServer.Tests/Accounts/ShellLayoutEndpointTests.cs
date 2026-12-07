// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Stratos.MediaServer.Tests.Streaming;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Accounts;

/// <summary>The profile's shell layout (S7020) on a started host: defaults, a stored choice, and a refused value.</summary>
public sealed class ShellLayoutEndpointTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"stratos-shell-layout-tests-{Guid.NewGuid():N}");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies the defaults (top, left), that a PUT is read back by the next GET, and that an unknown value is a 400 that changes nothing.</summary>
    [Fact]
    public async Task ShellLayout_GetPutGet_DefaultsThenStoredThenValidated()
    {
        // Arrange
        await using var world = await StreamWorld.StartAsync(_folder);

        // Act
        var before = await world.Client.GetFromJsonAsync<ShellLayoutDto>("/api/v1/accounts/me/shell-layout", StratosJson.Options, Cancel);
        using var put = await world.Client.PutAsJsonAsync("/api/v1/accounts/me/shell-layout", new ShellLayoutDto("bottom", "right"), StratosJson.Options, Cancel);
        var after = await world.Client.GetFromJsonAsync<ShellLayoutDto>("/api/v1/accounts/me/shell-layout", StratosJson.Options, Cancel);
        using var bad = await world.Client.PutAsJsonAsync("/api/v1/accounts/me/shell-layout", new ShellLayoutDto("middle", "right"), StratosJson.Options, Cancel);
        var unchanged = await world.Client.GetFromJsonAsync<ShellLayoutDto>("/api/v1/accounts/me/shell-layout", StratosJson.Options, Cancel);

        // Assert
        before.Should().Be(new ShellLayoutDto("top", "left"));
        put.StatusCode.Should().Be(HttpStatusCode.OK);
        after.Should().Be(new ShellLayoutDto("bottom", "right"));
        bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        unchanged.Should().Be(after);
    }
}
