// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Plugin.Abstractions;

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
