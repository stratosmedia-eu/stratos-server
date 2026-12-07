// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;
using Bogus;
using Stratos.Sdk.Errors;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Tests.Serialization;

/// <summary>
/// Checks the JSON conventions of <see cref="StratosJson"/>: camelCase, omitted nulls, enum strings,
/// and UTC dates.
/// </summary>
public sealed class StratosJsonTests
{
    private static readonly Faker _faker = new();

    /// <summary>
    /// Verifies camelCase names, omitted nulls, and a camelCase enum string in one object.
    /// </summary>
    [Fact]
    public void Serialize_ObjectWithNullAndEnum_FollowsTheConventions()
    {
        // Arrange
        var title = _faker.Random.AlphaNumeric(12);
        var sample = new Sample(title, MediaType.Audiobook, 5_400_000);

        // Act
        var json = JsonSerializer.Serialize(sample, StratosJson.Options);

        // Assert
        json.Should().Be($"{{\"displayTitle\":\"{title}\",\"mediaType\":\"audiobook\",\"durationMs\":5400000}}");
    }

    /// <summary>
    /// Verifies that an object survives a round trip, with and without its optional value.
    /// </summary>
    /// <param name="withOptional">Whether the optional property is set.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Deserialize_SerializedObject_RoundTrips(bool withOptional)
    {
        // Arrange
        var sample = new Sample(
            _faker.Lorem.Sentence(3),
            _faker.PickRandom<MediaType>(),
            _faker.Random.Long(0, 10_000_000),
            withOptional ? _faker.Internet.UrlRootedPath() : null);

        // Act
        var json = JsonSerializer.Serialize(sample, StratosJson.Options);
        var back = JsonSerializer.Deserialize<Sample>(json, StratosJson.Options);

        // Assert
        back.Should().Be(sample);
    }

    /// <summary>
    /// Verifies that a date is written in UTC with a <c>Z</c> suffix, whatever offset it had.
    /// </summary>
    /// <param name="offsetHours">The offset of the value being written, in hours.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(-8)]
    public void Serialize_DateTimeOffset_WritesUtcWithZSuffix(int offsetHours)
    {
        // Arrange
        var utc = new DateTimeOffset(2025, 10, 1, 14, 30, 0, TimeSpan.Zero);
        var value = new Stamp(utc.ToOffset(TimeSpan.FromHours(offsetHours)));

        // Act
        var json = JsonSerializer.Serialize(value, StratosJson.Options);

        // Assert
        json.Should().Be("{\"at\":\"2025-10-01T14:30:00Z\"}");
    }

    /// <summary>
    /// Verifies that fractions of a second are kept and still end in <c>Z</c>.
    /// </summary>
    [Fact]
    public void Serialize_DateTimeOffsetWithMilliseconds_KeepsThemAndEndsWithZ()
    {
        // Arrange
        var value = new Stamp(new DateTimeOffset(2025, 10, 1, 14, 30, 0, 250, TimeSpan.Zero));

        // Act
        var json = JsonSerializer.Serialize(value, StratosJson.Options);

        // Assert
        json.Should().Be("{\"at\":\"2025-10-01T14:30:00.25Z\"}");
    }

    /// <summary>
    /// Verifies that any ISO 8601 form is read as the same instant with a zero offset. A value
    /// without an offset counts as UTC, so the result does not depend on the machine's time zone.
    /// </summary>
    /// <param name="text">The date-time string in the JSON.</param>
    [Theory]
    [InlineData("2025-10-01T14:30:00Z")]
    [InlineData("2025-10-01T14:30:00+00:00")]
    [InlineData("2025-10-01T16:30:00+02:00")]
    [InlineData("2025-10-01T06:30:00-08:00")]
    [InlineData("2025-10-01T14:30:00")]
    public void Deserialize_AnyIsoDateTime_ReturnsUtc(string text)
    {
        // Arrange
        var json = $"{{\"at\":\"{text}\"}}";

        // Act
        var value = JsonSerializer.Deserialize<Stamp>(json, StratosJson.Options);

        // Assert
        value.Should().NotBeNull();
        value.At.Should().Be(new DateTimeOffset(2025, 10, 1, 14, 30, 0, TimeSpan.Zero));
        value.At.Offset.Should().Be(TimeSpan.Zero);
    }

    /// <summary>
    /// Verifies that a <see cref="DateTime"/> of any kind is written in UTC with a <c>Z</c> suffix
    /// and read back as UTC.
    /// </summary>
    /// <param name="kind">The kind of the value being written.</param>
    [Theory]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Unspecified)]
    [InlineData(DateTimeKind.Local)]
    public void Serialize_DateTimeOfAnyKind_WritesAndReadsUtc(DateTimeKind kind)
    {
        // Arrange
        var utc = new DateTime(2025, 10, 1, 14, 30, 0, DateTimeKind.Utc);
        var value = kind switch
        {
            DateTimeKind.Local => utc.ToLocalTime(),
            DateTimeKind.Unspecified => DateTime.SpecifyKind(utc, DateTimeKind.Unspecified),
            _ => utc,
        };

        // Act
        var json = JsonSerializer.Serialize(value, StratosJson.Options);
        var back = JsonSerializer.Deserialize<DateTime>(json, StratosJson.Options);

        // Assert
        json.Should().Be("\"2025-10-01T14:30:00Z\"");
        back.Should().Be(utc);
        back.Kind.Should().Be(DateTimeKind.Utc);
    }

    /// <summary>
    /// Verifies that values that are not ISO 8601 date-time strings are rejected.
    /// </summary>
    /// <param name="jsonValue">The JSON value in place of the date.</param>
    [Theory]
    [InlineData("\"yesterday\"")]
    [InlineData("\"01.10.2025\"")]
    [InlineData("1759329000")]
    public void Deserialize_NotAnIsoDateTime_ThrowsJsonException(string jsonValue)
    {
        // Arrange
        var json = $"{{\"at\":{jsonValue}}}";

        // Act
        var act = () => JsonSerializer.Deserialize<Stamp>(json, StratosJson.Options);

        // Assert
        act.Should().Throw<JsonException>();
    }

    /// <summary>
    /// Verifies that a missing required property is an error instead of a silent <c>null</c>.
    /// </summary>
    [Fact]
    public void Deserialize_MissingRequiredProperty_ThrowsJsonException()
    {
        // Act
        var act = () => JsonSerializer.Deserialize<Sample>("{\"mediaType\":\"video\",\"durationMs\":1}", StratosJson.Options);

        // Assert
        act.Should().Throw<JsonException>();
    }

    /// <summary>
    /// Verifies that <c>null</c> for a non-nullable property is an error.
    /// </summary>
    [Fact]
    public void Deserialize_NullForNonNullableProperty_ThrowsJsonException()
    {
        // Act
        var act = () => JsonSerializer.Deserialize<Sample>(
            "{\"displayTitle\":null,\"mediaType\":\"video\",\"durationMs\":1}",
            StratosJson.Options);

        // Assert
        act.Should().Throw<JsonException>();
    }

    /// <summary>
    /// Verifies that properties a newer server adds are ignored by an older client.
    /// </summary>
    [Fact]
    public void Deserialize_UnknownProperty_IgnoresIt()
    {
        // Arrange
        var json = "{\"displayTitle\":\"a\",\"mediaType\":\"video\",\"durationMs\":1,\"addedInV2\":true}";

        // Act
        var sample = JsonSerializer.Deserialize<Sample>(json, StratosJson.Options);

        // Assert
        sample.Should().Be(new Sample("a", MediaType.Video, 1));
    }

    /// <summary>
    /// Verifies that the shared options cannot be changed by a caller.
    /// </summary>
    [Fact]
    public void Options_Shared_AreReadOnlyAndTheSameInstance()
    {
        // Act
        var options = StratosJson.Options;

        // Assert
        options.IsReadOnly.Should().BeTrue();
        StratosJson.Options.Should().BeSameAs(options);
    }

    /// <summary>
    /// Verifies that a copy can be extended without touching the shared options.
    /// </summary>
    [Fact]
    public void CreateOptions_Copy_IsEditableAndKeepsTheConventions()
    {
        // Arrange
        var options = StratosJson.CreateOptions();

        var editableBeforeUse = !options.IsReadOnly;

        // Act
        options.WriteIndented = true;
        var json = JsonSerializer.Serialize(new Stamp(new DateTimeOffset(2025, 10, 1, 14, 30, 0, TimeSpan.Zero)), options);

        // Assert
        editableBeforeUse.Should().BeTrue();
        options.Should().NotBeSameAs(StratosJson.Options);
        StratosJson.Options.WriteIndented.Should().BeFalse();
        json.Should().Contain("\"at\": \"2025-10-01T14:30:00Z\"");
    }

    /// <summary>
    /// Verifies that applying the conventions to web-default options (case-insensitive names, numbers
    /// read from strings) replaces those defaults and resolves SDK types through the generated context first.
    /// </summary>
    [Fact]
    public void Apply_WebDefaults_ReplacesThemWithTheConventions()
    {
        // Arrange
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        // Act
        StratosJson.Apply(options);
        var json = JsonSerializer.Serialize(new Stamp(new DateTimeOffset(2025, 10, 1, 14, 30, 0, TimeSpan.Zero)), options);

        // Assert
        options.PropertyNameCaseInsensitive.Should().BeFalse();
        options.NumberHandling.Should().Be(System.Text.Json.Serialization.JsonNumberHandling.Strict);
        options.DefaultIgnoreCondition.Should().Be(System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull);
        options.TypeInfoResolverChain[0].Should().BeSameAs(StratosJsonContext.Default);
        json.Should().Be("{\"at\":\"2025-10-01T14:30:00Z\"}");
    }

    /// <summary>
    /// Verifies that the source-generated context applies the same conventions as the shared
    /// options, so AOT clients and the server produce the same JSON.
    /// </summary>
    [Fact]
    public void StratosJsonContext_SdkType_SerializesLikeTheSharedOptions()
    {
        // Arrange
        var problem = new ProblemDetailsDto(
            ProblemTypes.NotFound,
            _faker.Lorem.Sentence(3),
            404,
            TraceId: _faker.Random.Hexadecimal(32, string.Empty));

        // Act
        var fromContext = JsonSerializer.Serialize(problem, StratosJsonContext.Default.ProblemDetailsDto);
        var fromOptions = JsonSerializer.Serialize(problem, StratosJson.Options);

        // Assert
        fromContext.Should().Be(fromOptions);
        // ":null", not "null": the random title may hold the Latin word "nulla" (seen in CI).
        fromContext.Should().NotContain(":null").And.Contain("\"traceId\"");
    }

    /// <summary>
    /// Verifies that the context's own options match the shared ones setting by setting, so a
    /// convention changed in one place cannot be forgotten in the other.
    /// </summary>
    [Fact]
    public void StratosJsonContext_Options_MatchTheSharedOptions()
    {
        // Arrange
        var context = StratosJsonContext.Default.Options;
        var shared = StratosJson.Options;

        // Assert
        context.PropertyNamingPolicy.Should().BeSameAs(shared.PropertyNamingPolicy);
        context.DefaultIgnoreCondition.Should().Be(shared.DefaultIgnoreCondition);
        context.RespectNullableAnnotations.Should().Be(shared.RespectNullableAnnotations);
        context.RespectRequiredConstructorParameters.Should().Be(shared.RespectRequiredConstructorParameters);
        context.PropertyNameCaseInsensitive.Should().Be(shared.PropertyNameCaseInsensitive);
        context.NumberHandling.Should().Be(shared.NumberHandling);
        context.Converters.Select(converter => converter.GetType())
            .Should().BeEquivalentTo(shared.Converters.Select(converter => converter.GetType()));
    }

    /// <summary>
    /// Verifies that the shared options resolve SDK types from the source-generated context, not by reflection.
    /// </summary>
    [Fact]
    public void Options_SdkType_IsResolvedBySourceGeneration()
    {
        // Act
        var first = StratosJson.Options.TypeInfoResolverChain[0];

        // Assert
        first.Should().BeOfType<StratosJsonContext>();
        first.GetTypeInfo(typeof(ProblemDetailsDto), StratosJson.Options).Should().NotBeNull();
    }

    private sealed record Sample(
        string DisplayTitle,
        MediaType MediaType,
        long DurationMs,
        string? CoverUrl = null);

    private sealed record Stamp([property: JsonRequired] DateTimeOffset At);
}
