// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Stratos.MediaServer.Validation;
using Stratos.Sdk.Errors;

namespace Stratos.MediaServer.Tests.Validation;

/// <summary>Tests the validation endpoint filter.</summary>
public sealed class ValidationFilterTests
{
    /// <summary>Verifies that an invalid request is a 400 Problem Details body that lists the fields.</summary>
    [Fact]
    public async Task WithValidation_InvalidRequest_Returns400WithFieldErrors()
    {
        // Arrange
        using var host = TestHost.Create();
        host.Builder.Services.AddSingleton<IRequestValidator<NameRequest>, NameValidator>();
        await using var running = await host.StartAsync(app =>
            app.MapPost("/test/names", (NameRequest request) => Results.Ok(request)).WithValidation<NameRequest>(), TestContext.Current.CancellationToken);

        // Act
        var response = await running.Client.PostAsJsonAsync("/test/names", new NameRequest(" "), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsDto>(TestContext.Current.CancellationToken);
        problem!.Type.Should().Be(ProblemTypes.Validation);
        problem.Errors!["name"].Should().ContainSingle().Which.Should().Be("Name is required.");
        problem.TraceId.Should().NotBeNullOrWhiteSpace();
    }

    /// <summary>Verifies that a valid request reaches the handler.</summary>
    [Fact]
    public async Task WithValidation_ValidRequest_RunsTheHandler()
    {
        // Arrange
        using var host = TestHost.Create();
        host.Builder.Services.AddSingleton<IRequestValidator<NameRequest>, NameValidator>();
        await using var running = await host.StartAsync(app =>
            app.MapPost("/test/names", (NameRequest request) => Results.Ok(request)).WithValidation<NameRequest>(), TestContext.Current.CancellationToken);

        // Act
        var response = await running.Client.PostAsJsonAsync("/test/names", new NameRequest("Movies"), cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<NameRequest>(TestContext.Current.CancellationToken))!.Name.Should().Be("Movies");
    }

    /// <summary>A request with one field.</summary>
    /// <param name="Name">The name; must not be blank.</param>
    internal sealed record NameRequest(string Name);

    private sealed class NameValidator : IRequestValidator<NameRequest>
    {
        public IReadOnlyDictionary<string, string[]> Validate(NameRequest request) =>
            string.IsNullOrWhiteSpace(request.Name)
                ? new Dictionary<string, string[]> { ["name"] = ["Name is required."] }
                : new Dictionary<string, string[]>();
    }
}
