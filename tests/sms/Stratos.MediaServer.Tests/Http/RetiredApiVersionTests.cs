// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using Stratos.Sdk.Errors;

namespace Stratos.MediaServer.Tests.Http;

/// <summary>Tests the retired-version response and startup validation.</summary>
public sealed class RetiredApiVersionTests
{
    private static readonly string[] _retired =
    [
        "--Api:RetiredVersions:0:Version=v0",
        "--Api:RetiredVersions:0:Sunset=2027-01-01",
        "--Api:RetiredVersions:0:Successor=v1",
    ];

    /// <summary>Answers retired paths with 410 and the configured sunset and successor.</summary>
    [Fact]
    public async Task RetiredVersion_ReturnsProblemDetailsWithSunsetAndSuccessorLink()
    {
        // Arrange
        using var host = TestHost.Create(_retired);
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        using var response = await running.Client.GetAsync("/api/v0/items/42", TestContext.Current.CancellationToken);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsDto>(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Gone);
        response.Content.Headers.ContentType!.MediaType.Should().Be(ProblemDetailsDto.ContentType);
        response.Headers.GetValues("Sunset").Single().Should().Be("Fri, 01 Jan 2027 00:00:00 GMT");
        response.Headers.GetValues("Link").Single().Should().Be("</api/v1>; rel=\"successor-version\"");
        problem!.Type.Should().Be("https://stratosmedia.eu/errors/api-version-retired");
        problem.Status.Should().Be(410);
        problem.Extensions!["code"].GetString().Should().Be("client_upgrade_required");
    }

    /// <summary>Refuses to start when a retired version has no sunset date.</summary>
    [Fact]
    public async Task RetiredVersionWithoutSunset_FailsStartupValidation()
    {
        using var host = TestHost.Create(
            "--Api:RetiredVersions:0:Version=v0",
            "--Api:RetiredVersions:0:Successor=v1");
        await using var app = host.Build();

        var start = () => app.StartAsync(TestContext.Current.CancellationToken);
        await start.Should().ThrowAsync<OptionsValidationException>();
    }

    /// <summary>Keeps unknown versions on the existing plain 404 path.</summary>
    [Fact]
    public async Task UnknownApiVersion_ReturnsPlain404()
    {
        using var host = TestHost.Create(_retired);
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        using var response = await running.Client.GetAsync("/api/v9/items/42", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be("Not Found");
    }
}
