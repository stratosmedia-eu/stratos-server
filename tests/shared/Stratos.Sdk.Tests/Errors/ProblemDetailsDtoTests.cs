// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Bogus;
using Stratos.Sdk.Errors;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Tests.Errors;

/// <summary>
/// Checks <see cref="ProblemDetailsDto"/> against RFC 9457 and the error format in api-conventions.md.
/// </summary>
public sealed class ProblemDetailsDtoTests
{
    private static readonly Faker _faker = new();

    /// <summary>
    /// Verifies that the example error response from api-conventions.md is read field by field.
    /// </summary>
    [Fact]
    public void Deserialize_DocumentedExample_ReadsEveryField()
    {
        // Arrange
        const string Json = """
            {
              "type": "https://stratosmedia.eu/errors/not-found",
              "title": "Library not found",
              "status": 404,
              "detail": "No library exists with ID '550e8400-e29b-41d4-a716-446655440000'",
              "traceId": "00-abc123-def456-01"
            }
            """;

        // Act
        var problem = JsonSerializer.Deserialize<ProblemDetailsDto>(Json, StratosJson.Options);

        // Assert
        problem.Should().NotBeNull();
        problem.Type.Should().Be(ProblemTypes.NotFound);
        problem.Title.Should().Be("Library not found");
        problem.Status.Should().Be(404);
        problem.Detail.Should().Contain("550e8400");
        problem.TraceId.Should().Be("00-abc123-def456-01");
        problem.Instance.Should().BeNull();
        problem.Errors.Should().BeNull();
        problem.Extensions.Should().BeNull();
    }

    /// <summary>
    /// Verifies that only the members that are set are written, in camelCase.
    /// </summary>
    [Fact]
    public void Serialize_PartlyFilledProblem_OmitsNullMembers()
    {
        // Arrange
        var title = _faker.Random.AlphaNumeric(10);
        var problem = new ProblemDetailsDto(ProblemTypes.Conflict, title, 409);

        // Act
        var json = JsonSerializer.Serialize(problem, StratosJson.Options);

        // Assert
        json.Should().Be($"{{\"type\":\"https://stratosmedia.eu/errors/conflict\",\"title\":\"{title}\",\"status\":409}}");
    }

    /// <summary>
    /// Verifies that a validation problem keeps its per-field messages, and their keys as sent, through a round trip.
    /// </summary>
    [Fact]
    public void Deserialize_ValidationProblem_RoundTripsFieldErrors()
    {
        // Arrange
        var message = _faker.Lorem.Sentence(4);
        var problem = new ProblemDetailsDto(
            ProblemTypes.Validation,
            _faker.Lorem.Sentence(2),
            400,
            _faker.Lorem.Sentence(6),
            _faker.Internet.UrlRootedPath(),
            _faker.Random.Hexadecimal(32, string.Empty),
            new Dictionary<string, IReadOnlyList<string>> { ["pageSize"] = [message], ["Path.Root"] = [message, message] });

        // Act
        var json = JsonSerializer.Serialize(problem, StratosJson.Options);
        var back = JsonSerializer.Deserialize<ProblemDetailsDto>(json, StratosJson.Options);

        // Assert
        json.Should().Contain("\"errors\":{\"pageSize\":[").And.Contain("\"Path.Root\":[");
        back.Should().BeEquivalentTo(problem);
    }

    /// <summary>
    /// Verifies that a body without a type gets the RFC 9457 default <c>about:blank</c>.
    /// </summary>
    [Fact]
    public void Deserialize_NoType_DefaultsToAboutBlank()
    {
        // Act
        var problem = JsonSerializer.Deserialize<ProblemDetailsDto>("{\"status\":502}", StratosJson.Options);

        // Assert
        problem.Should().NotBeNull();
        problem.Type.Should().Be(ProblemTypes.AboutBlank);
        problem.Status.Should().Be(502);
    }

    /// <summary>
    /// Verifies that extension members this SDK does not know are kept and written back.
    /// </summary>
    [Fact]
    public void Deserialize_UnknownExtensionMembers_KeepsThemOnRoundTrip()
    {
        // Arrange
        const string Json = "{\"type\":\"https://stratosmedia.eu/errors/rate-limited\",\"status\":429,\"retryAfterMs\":1500}";

        // Act
        var problem = JsonSerializer.Deserialize<ProblemDetailsDto>(Json, StratosJson.Options);
        var json = JsonSerializer.Serialize(problem, StratosJson.Options);

        // Assert
        problem.Should().NotBeNull();
        problem.Type.Should().Be(ProblemTypes.RateLimited);
        problem.Extensions.Should().ContainKey("retryAfterMs");
        problem.Extensions["retryAfterMs"].GetInt64().Should().Be(1500);
        json.Should().Be(Json);
    }

    /// <summary>
    /// Verifies the catalog: every type URI is unique and lives under <c>https://stratosmedia.eu/errors/</c>
    /// in kebab-case.
    /// </summary>
    [Fact]
    public void ProblemTypes_Catalog_UsesUniqueKebabCaseUrisUnderTheBase()
    {
        // Arrange
        string[] catalog =
        [
            ProblemTypes.Validation, ProblemTypes.Unauthorized, ProblemTypes.Forbidden, ProblemTypes.NotFound,
            ProblemTypes.Conflict, ProblemTypes.RateLimited, ProblemTypes.Internal, ProblemTypes.Unavailable,
        ];

        // Assert
        ProblemTypes.BaseUri.Should().Be("https://stratosmedia.eu/errors/");
        catalog.Should().OnlyHaveUniqueItems();
        catalog.Should().AllSatisfy(uri => uri.Should().MatchRegex("^https://stratosmedia\\.eu/errors/[a-z]+(-[a-z]+)*$"));
        ProblemDetailsDto.ContentType.Should().Be("application/problem+json");
    }
}
