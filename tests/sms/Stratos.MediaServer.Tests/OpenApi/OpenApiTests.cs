// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Stratos.MediaServer.AdminListener;

namespace Stratos.MediaServer.Tests.OpenApi;

/// <summary>Tests the OpenAPI document and the Development-only UI.</summary>
public sealed class OpenApiTests
{
    /// <summary>Verifies that <c>/openapi/v1.json</c> serves a document that lists the mapped endpoints.</summary>
    [Fact]
    public async Task OpenApiDocument_Requested_ListsTheEndpoints()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(app => app.MapGet("/api/v1/test-items", () => Results.Ok()), TestContext.Current.CancellationToken);

        // Act
        var response = await running.Client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        document.RootElement.TryGetProperty("openapi", out _).Should().BeTrue();
        document.RootElement.GetProperty("paths").TryGetProperty("/api/v1/test-items", out _).Should().BeTrue();
    }

    /// <summary>Verifies that the public document leaves out every administration route (D-37: nothing on the media port shows that an admin API exists).</summary>
    [Fact]
    public async Task OpenApiDocument_AdminRoute_IsNotListed()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(
            app =>
            {
                app.MapGet("/api/v1/test-items", () => Results.Ok());
                app.MapGet("/api/v1/test-admin", () => Results.Ok()).OnAdminListener();
            },
            TestContext.Current.CancellationToken);

        // Act
        var response = await running.Client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        // Assert
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var paths = document.RootElement.GetProperty("paths");
        paths.TryGetProperty("/api/v1/test-items", out _).Should().BeTrue();
        paths.TryGetProperty("/api/v1/test-admin", out _).Should().BeFalse();
    }

    /// <summary>Verifies that the Scalar UI is mapped in Development and in no other environment.</summary>
    /// <param name="environment">The hosting environment.</param>
    /// <param name="expected">The status code of <c>/scalar</c>.</param>
    [Theory]
    [InlineData("Testing", HttpStatusCode.NotFound)]
    [InlineData("Production", HttpStatusCode.NotFound)]
    [InlineData("Development", HttpStatusCode.OK)]
    public async Task ScalarUi_Requested_OnlyExistsInDevelopment(string environment, HttpStatusCode expected)
    {
        // Arrange
        using var host = TestHost.Create($"--environment={environment}");
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var response = await running.Client.GetAsync("/scalar", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(expected);
    }

    /// <summary>Verifies that every operation of the native API has a summary and a tag, so a new endpoint cannot skip them.</summary>
    [Fact]
    public async Task OpenApiDocument_NativeApiOperations_AllHaveSummaryAndTag()
    {
        // Arrange
        using var host = TestHost.Create("--Apps:Enabled=true", "--Orbit:Enabled=true", "--Plugins:photos:Enabled=true");
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var response = await running.Client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var missing = new List<string>();
        var operations = 0;
        foreach (var path in document.RootElement.GetProperty("paths").EnumerateObject()
            .Where(p => p.Name.StartsWith("/api/v1/", StringComparison.Ordinal)))
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                operations++;
                var hasSummary = operation.Value.TryGetProperty("summary", out var summary)
                    && !string.IsNullOrWhiteSpace(summary.GetString());
                var hasTag = operation.Value.TryGetProperty("tags", out var tags) && tags.GetArrayLength() > 0;
                if (!hasSummary || !hasTag)
                {
                    missing.Add($"{operation.Name.ToUpperInvariant()} {path.Name}");
                }
            }
        }

        operations.Should().BeGreaterThan(0);
        missing.Should().BeEmpty("every operation needs WithSummary and WithTags");
    }

    /// <summary>Verifies that every native API operation declares its responses in the OpenAPI document.</summary>
    [Fact]
    public async Task OpenApiDocument_NativeApiOperations_DeclareTheirResponses()
    {
        // Arrange
        using var host = TestHost.Create("--Apps:Enabled=true", "--Orbit:Enabled=true", "--Plugins:photos:Enabled=true");
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var response = await running.Client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var failing = new List<string>();
        var operations = 0;

        foreach (var path in document.RootElement.GetProperty("paths").EnumerateObject()
            .Where(p => p.Name.StartsWith("/api/v1/", StringComparison.Ordinal)))
        {
            foreach (var operation in path.Value.EnumerateObject())
            {
                if (!operation.Value.TryGetProperty("tags", out var tags) || tags.GetArrayLength() == 0)
                {
                    continue;
                }

                var firstTag = tags[0].GetString();
                operations++;
                var opLabel = $"{operation.Name.ToUpperInvariant()} {path.Name} [{firstTag}]";

                if (!operation.Value.TryGetProperty("responses", out var responses))
                {
                    failing.Add($"{opLabel}: no responses");
                    continue;
                }

                var okResponses = responses.EnumerateObject().Where(r => r.Name.Length == 3 && r.Name[0] == '2').ToList();
                if (okResponses.Count == 0)
                {
                    failing.Add($"{opLabel}: no 2xx response");
                    continue;
                }

                foreach (var resp in okResponses)
                {
                    if (resp.Name is "200" or "201")
                    {
                        if (!resp.Value.TryGetProperty("content", out var content) || !content.EnumerateObject().Any())
                        {
                            failing.Add($"{opLabel}: {resp.Name} has no content");
                            break;
                        }

                        if (content.TryGetProperty("application/json", out var jsonContent))
                        {
                            if (!jsonContent.TryGetProperty("schema", out _))
                            {
                                failing.Add($"{opLabel}: {resp.Name} application/json has no schema");
                                break;
                            }
                        }
                    }
                }
            }
        }

        operations.Should().BeGreaterThan(0);
        failing.Should().BeEmpty("operations without response declaration:\n{0}", string.Join("\n", failing));
    }

    /// <summary>Verifies that the date properties of <c>TokenResponse</c> are <c>type: string, format: date-time</c> in the document.</summary>
    [Fact]
    public async Task OpenApiDocument_TokenResponseDates_AreDateTimeStrings()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var response = await running.Client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var properties = document.RootElement.GetProperty("components").GetProperty("schemas")
            .GetProperty("TokenResponse").GetProperty("properties");
        foreach (var name in new[] { "expiresAt", "refreshTokenExpiresAt" })
        {
            var property = properties.GetProperty(name);
            property.TryGetProperty("type", out var type).Should().BeTrue($"{name} must declare a type");
            var types = type.ValueKind == JsonValueKind.Array
                ? type.EnumerateArray().Select(t => t.GetString()).ToList()
                : [type.GetString()];
            types.Should().Contain("string", $"{name} must be a string");
            property.GetProperty("format").GetString().Should().Be("date-time", $"{name} must have format date-time");
        }

        foreach (var property in properties.EnumerateObject()
            .Where(p => p.Value.TryGetProperty("format", out var f) && f.GetString() == "date-time"))
        {
            property.Value.TryGetProperty("type", out _).Should().BeTrue($"{property.Name} has format date-time but no type");
        }
    }

    /// <summary>Verifies that properties the serializer omits when null are optional and not nullable in a response schema, while request bodies keep <c>null</c>.</summary>
    [Fact]
    public async Task OpenApiDocument_OmittedWhenNullResponseProperties_AreOptionalAndNotNullable()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var response = await running.Client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        var token = schemas.GetProperty("TokenResponse");
        var required = token.GetProperty("required").EnumerateArray().Select(r => r.GetString()).ToList();
        required.Should().Contain("accessToken").And.NotContain(["profileId", "refreshToken"]);
        foreach (var name in new[] { "profileId", "refreshToken" })
        {
            var property = token.GetProperty("properties").GetProperty(name);
            property.GetProperty("type").ToString().Should().NotContain("null", $"{name} is omitted, never null");
        }

        schemas.GetProperty("TokenResponse").GetProperty("properties").GetProperty("accessToken")
            .GetProperty("type").ToString().Should().Be("string");
    }
}
