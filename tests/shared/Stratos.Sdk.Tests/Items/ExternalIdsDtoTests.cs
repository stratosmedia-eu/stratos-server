// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Stratos.Sdk.Items;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Tests.Items;

/// <summary>
/// Checks the lookup, equality, and JSON form of <see cref="ExternalIdsDto"/>.
/// </summary>
public sealed class ExternalIdsDtoTests
{
    /// <summary>
    /// Verifies that identifiers are found by provider key and that a missing provider gives <c>null</c>.
    /// </summary>
    [Fact]
    public void Get_KnownAndUnknownProviders_ReturnsIdOrNull()
    {
        // Arrange
        var ids = new ExternalIdsDto(new Dictionary<string, string> { ["tmdb"] = "603", ["imdb"] = "tt0133093", ["anilist"] = "1" });

        // Assert
        ids.Tmdb.Should().Be("603");
        ids.Imdb.Should().Be("tt0133093");
        ids.Tvdb.Should().BeNull();
        ids.Get("anilist").Should().Be("1");
        ids.Get("TMDB").Should().BeNull("provider keys are case-sensitive");
    }

    /// <summary>
    /// Verifies value equality that ignores the order of the pairs, which clients rely on when merging servers.
    /// </summary>
    [Fact]
    public void Equals_SamePairsInAnyOrder_AreEqual()
    {
        // Arrange
        var first = new ExternalIdsDto(new Dictionary<string, string> { ["tmdb"] = "603", ["imdb"] = "tt0133093" });
        var second = new ExternalIdsDto(new Dictionary<string, string> { ["imdb"] = "tt0133093", ["tmdb"] = "603" });
        var different = new ExternalIdsDto(new Dictionary<string, string> { ["tmdb"] = "604", ["imdb"] = "tt0133093" });
        var fewer = new ExternalIdsDto(new Dictionary<string, string> { ["tmdb"] = "603" });

        // Assert
        first.Should().Be(second);
        first.GetHashCode().Should().Be(second.GetHashCode());
        first.Should().NotBe(different);
        first.Should().NotBe(fewer);
        ExternalIdsDto.Empty.Should().Be(new ExternalIdsDto([]));
    }

    /// <summary>
    /// Verifies that the value does not change when the dictionary it was created from changes.
    /// </summary>
    [Fact]
    public void Constructor_SourceChangedAfterwards_KeepsItsOwnCopy()
    {
        // Arrange
        var source = new Dictionary<string, string> { ["tmdb"] = "603" };
        var ids = new ExternalIdsDto(source);

        // Act
        source["tmdb"] = "changed";
        source["imdb"] = "added";

        // Assert
        ids.Values.Should().Equal(new Dictionary<string, string> { ["tmdb"] = "603" });
    }

    /// <summary>
    /// Verifies the flat JSON object form, with keys in a stable order, including providers the SDK does not know.
    /// </summary>
    [Fact]
    public void Serialize_Ids_WritesAFlatObjectSortedByProvider()
    {
        // Arrange
        var ids = new ExternalIdsDto(new Dictionary<string, string> { ["tmdb"] = "603", ["anilist"] = "1", ["imdb"] = "tt0133093" });

        // Assert
        JsonSnapshot.ShouldMatch(ids, """{ "anilist": "1", "imdb": "tt0133093", "tmdb": "603" }""");
        JsonSnapshot.ShouldMatch(ExternalIdsDto.Empty, "{}");
    }

    /// <summary>
    /// Verifies that JSON that is not an object of strings is rejected.
    /// </summary>
    /// <param name="json">The JSON text to read.</param>
    [Theory]
    [InlineData("[]")]
    [InlineData("\"tmdb\"")]
    [InlineData("{\"tmdb\":603}")]
    [InlineData("{\"tmdb\":null}")]
    [InlineData("{\"tmdb\":{\"id\":\"603\"}}")]
    public void Deserialize_NotAnObjectOfStrings_ThrowsJsonException(string json)
    {
        // Act
        var act = () => JsonSerializer.Deserialize<ExternalIdsDto>(json, StratosJson.Options);

        // Assert
        act.Should().Throw<JsonException>();
    }
}
