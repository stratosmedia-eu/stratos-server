// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Stratos.Core.Results;
using Stratos.MediaServer.Http;
using Stratos.Sdk.Errors;

namespace Stratos.MediaServer.Tests.Http;

/// <summary>Tests the mapping of results, failures, and exceptions to Problem Details responses.</summary>
public sealed class ErrorHandlingTests
{
    private const string Secret = "connection string with a password";

    /// <summary>Verifies that a failed result of kind NotFound becomes a 404 Problem Details body with code and trace id.</summary>
    [Fact]
    public async Task ToHttpResult_NotFoundResult_Returns404ProblemDetails()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(app => app.MapGet(
            "/test/library",
            () => Result.Failure<string>(Error.NotFound("library.notFound", "No library exists with that ID.")).ToHttpResult()), TestContext.Current.CancellationToken);

        // Act
        var response = await running.Client.GetAsync("/test/library", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be(ProblemDetailsDto.ContentType);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsDto>(TestContext.Current.CancellationToken);
        problem!.Type.Should().Be(ProblemTypes.NotFound);
        problem.Status.Should().Be(404);
        problem.Detail.Should().Be("No library exists with that ID.");
        problem.TraceId.Should().NotBeNullOrWhiteSpace();
        problem.Extensions!["code"].GetString().Should().Be("library.notFound");
    }

    /// <summary>Verifies the status code of every error kind.</summary>
    /// <param name="kind">The error kind.</param>
    /// <param name="status">The expected HTTP status code.</param>
    [Theory]
    [InlineData(ErrorKind.Validation, 400)]
    [InlineData(ErrorKind.Unauthorized, 401)]
    [InlineData(ErrorKind.Forbidden, 403)]
    [InlineData(ErrorKind.NotFound, 404)]
    [InlineData(ErrorKind.Conflict, 409)]
    [InlineData(ErrorKind.Unprocessable, 422)]
    [InlineData(ErrorKind.Unexpected, 500)]
    public void ToStatusCode_EveryKind_MapsToTheDocumentedStatus(ErrorKind kind, int status) =>
        kind.ToStatusCode().Should().Be(status);

    /// <summary>Verifies that a successful result with a value is a 200 with the value, and one without a value a 204.</summary>
    [Fact]
    public async Task ToHttpResult_Success_ReturnsOkAndNoContent()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(app =>
        {
            app.MapGet("/test/value", () => Result.Success("hello").ToHttpResult());
            app.MapDelete("/test/value", () => Result.Success().ToHttpResult());
        }, TestContext.Current.CancellationToken);

        // Act
        var ok = await running.Client.GetAsync("/test/value", TestContext.Current.CancellationToken);
        var noContent = await running.Client.DeleteAsync("/test/value", TestContext.Current.CancellationToken);

        // Assert
        ok.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ok.Content.ReadFromJsonAsync<string>(TestContext.Current.CancellationToken)).Should().Be("hello");
        noContent.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    /// <summary>Verifies that a thrown exception is logged and becomes a 500 without its message or stack trace.</summary>
    [Fact]
    public async Task UnhandledException_Thrown_Returns500WithoutStackTrace()
    {
        // Arrange
        using var host = TestHost.Create();
        var logs = new CollectingLoggerProvider();
        host.Builder.Logging.AddProvider(logs);
        await using var running = await host.StartAsync(app => app.MapGet(
            "/test/boom",
            IResult () => throw new InvalidOperationException(Secret)), TestContext.Current.CancellationToken);

        // Act
        var response = await running.Client.GetAsync("/test/boom", TestContext.Current.CancellationToken);

        // Assert
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType!.MediaType.Should().Be(ProblemDetailsDto.ContentType);
        body.Should().NotContain(Secret).And.NotContain("InvalidOperationException").And.NotContain(" at ");
        var problem = System.Text.Json.JsonSerializer.Deserialize<ProblemDetailsDto>(body, Stratos.Sdk.Serialization.StratosJson.Options);
        problem!.Type.Should().Be(ProblemTypes.Internal);
        problem.TraceId.Should().NotBeNullOrWhiteSpace();
        logs.Entries.Should().Contain(entry => entry.Level == LogLevel.Error && entry.Exception is InvalidOperationException);
    }

    /// <summary>Verifies that a body that is not valid JSON is a 400, not a 500.</summary>
    [Fact]
    public async Task UnreadableBody_Posted_Returns400()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(app => app.MapPost("/test/echo", (Echo request) => request.Text), TestContext.Current.CancellationToken);
        using var content = new StringContent("{ not json", System.Text.Encoding.UTF8, "application/json");

        // Act
        var response = await running.Client.PostAsync("/test/echo", content, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetailsDto>(TestContext.Current.CancellationToken);
        problem!.Type.Should().Be(ProblemTypes.Validation);
    }

    /// <summary>Verifies that a route that does not exist answers the one plain 404 of every unknown path (SEC-08.1), not a body that names the API.</summary>
    [Fact]
    public async Task UnknownRoute_Requested_ReturnsThePlain404()
    {
        // Arrange
        using var host = TestHost.Create();
        await using var running = await host.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var response = await running.Client.GetAsync("/api/v1/nothing-here", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be("Not Found");
    }

    private sealed record Echo(string Text);
}
