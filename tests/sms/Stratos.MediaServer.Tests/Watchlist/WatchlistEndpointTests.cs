// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Plugin.Abstractions;

namespace Stratos.MediaServer.Tests.Watchlist;

/// <summary>"My list" routes (PROG-06) in the real host: an unknown item is a 404, an empty list is empty, and paging is checked.</summary>
public sealed class WatchlistEndpointTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that putting an unknown item on the list is a 404, and that taking it off is a 404 too.</summary>
    [Fact]
    public async Task Watchlist_UnknownItem_IsNotFound()
    {
        // Arrange
        using var host = TestHost.Create(Array.Empty<IStratosPlugin>());
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);
        var unknown = Guid.CreateVersion7();

        // Act
        using var added = await running.Client.PutAsync($"/api/v1/accounts/me/watchlist/{unknown}", null, Cancel);
        using var removed = await running.Client.DeleteAsync($"/api/v1/accounts/me/watchlist/{unknown}", Cancel);

        // Assert
        added.StatusCode.Should().Be(HttpStatusCode.NotFound);
        removed.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies that an empty list is an empty page, and that a page size above the maximum is a 400.</summary>
    [Fact]
    public async Task Watchlist_EmptyList_IsAnEmptyPage_AndPageSizeIsChecked()
    {
        // Arrange
        using var host = TestHost.Create(Array.Empty<IStratosPlugin>());
        await using var running = await host.StartAsync(cancellationToken: Cancel);
        await running.SignInAsAdminAsync(Cancel);

        // Act
        var page = await running.Client.GetStringAsync("/api/v1/accounts/me/watchlist", Cancel);
        using var tooBig = await running.Client.GetAsync("/api/v1/accounts/me/watchlist?pageSize=500", Cancel);

        // Assert
        page.Should().Contain("\"totalItems\":0");
        tooBig.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
