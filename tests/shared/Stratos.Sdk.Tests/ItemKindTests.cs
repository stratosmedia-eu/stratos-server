// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;

namespace Stratos.Sdk.Tests;

/// <summary>
/// Checks the key validation, equality, and JSON form of <see cref="ItemKind"/>.
/// </summary>
public sealed class ItemKindTests
{
    /// <summary>
    /// Verifies that well-formed keys are accepted and kept unchanged.
    /// </summary>
    /// <param name="key">A valid item kind key.</param>
    [Theory]
    [InlineData("movie")]
    [InlineData("podcastEpisode")]
    [InlineData("myPlugin.lecture")]
    [InlineData("a1.b2.c3")]
    public void Create_ValidKey_KeepsTheKey(string key)
    {
        // Act
        var kind = ItemKind.Create(key);

        // Assert
        kind.Value.Should().Be(key);
        kind.ToString().Should().Be(key);
    }

    /// <summary>
    /// Verifies that malformed keys are rejected by both factory methods.
    /// </summary>
    /// <param name="key">An invalid item kind key.</param>
    [Theory]
    [InlineData("")]
    [InlineData("Movie")]
    [InlineData("1movie")]
    [InlineData("tv show")]
    [InlineData("tv-show")]
    [InlineData(".movie")]
    [InlineData("movie.")]
    [InlineData("my..kind")]
    [InlineData("my.Kind")]
    [InlineData("épisode")]
    public void Create_InvalidKey_ThrowsArgumentException(string key)
    {
        // Act
        var act = () => ItemKind.Create(key);
        var created = ItemKind.TryCreate(key, out var kind);

        // Assert
        act.Should().Throw<ArgumentException>();
        created.Should().BeFalse();
        kind.Should().Be(ItemKind.Unknown);
    }

    /// <summary>
    /// Verifies that a key may be exactly <see cref="ItemKind.MaxLength"/> characters long but not longer.
    /// </summary>
    [Fact]
    public void TryCreate_KeyAtAndOverMaxLength_AcceptsOnlyTheFirst()
    {
        // Arrange
        var longest = new string('a', ItemKind.MaxLength);
        var tooLong = longest + "a";

        // Act
        var longestAccepted = ItemKind.TryCreate(longest, out _);
        var tooLongAccepted = ItemKind.TryCreate(tooLong, out _);

        // Assert
        longestAccepted.Should().BeTrue();
        tooLongAccepted.Should().BeFalse();
    }

    /// <summary>
    /// Verifies that <c>null</c> is not a valid key.
    /// </summary>
    [Fact]
    public void TryCreate_Null_ReturnsFalse()
    {
        // Act
        var created = ItemKind.TryCreate(null, out var kind);

        // Assert
        created.Should().BeFalse();
        kind.Should().Be(ItemKind.Unknown);
    }

    /// <summary>
    /// Verifies that the default value behaves as <see cref="ItemKind.Unknown"/>.
    /// </summary>
    [Fact]
    public void Default_Value_EqualsUnknown()
    {
        // Arrange
        var kind = default(ItemKind);

        // Assert
        kind.Should().Be(ItemKind.Unknown);
        kind.Value.Should().Be("unknown");
        kind.GetHashCode().Should().Be(ItemKind.Unknown.GetHashCode());
    }

    /// <summary>
    /// Verifies that two kinds with the same key are equal and that keys are case-sensitive.
    /// </summary>
    [Fact]
    public void Equals_SameAndDifferentKeys_ComparesByKey()
    {
        // Arrange
        var created = ItemKind.Create("episode");

        // Assert
        (created == ItemKind.Episode).Should().BeTrue();
        created.GetHashCode().Should().Be(ItemKind.Episode.GetHashCode());
        (created != ItemKind.Season).Should().BeTrue();
        ItemKind.Create("podcastEpisode").Should().NotBe(ItemKind.Create("podcastepisode"));
    }

    /// <summary>
    /// Verifies the keys of the well-known kinds, which are part of the public contract.
    /// </summary>
    [Fact]
    public void WellKnownKinds_Values_AreTheContractKeys()
    {
        // Assert
        ItemKind.Unknown.Value.Should().Be("unknown");
        ItemKind.Movie.Value.Should().Be("movie");
        ItemKind.Series.Value.Should().Be("series");
        ItemKind.Season.Value.Should().Be("season");
        ItemKind.Episode.Value.Should().Be("episode");
    }

    /// <summary>
    /// Verifies that a kind is written to JSON as its plain key string.
    /// </summary>
    [Fact]
    public void Serialize_Kind_WritesTheKeyString()
    {
        // Act
        var json = JsonSerializer.Serialize(ItemKind.Episode);

        // Assert
        json.Should().Be("\"episode\"");
    }

    /// <summary>
    /// Verifies that a kind this SDK version does not know survives a round trip unchanged,
    /// which is why the type is a string key and not an enum.
    /// </summary>
    [Fact]
    public void Deserialize_KindUnknownToTheSdk_RoundTripsUnchanged()
    {
        // Arrange
        const string Json = "\"myPlugin.lecture\"";

        // Act
        var kind = JsonSerializer.Deserialize<ItemKind>(Json);
        var json = JsonSerializer.Serialize(kind);

        // Assert
        kind.Value.Should().Be("myPlugin.lecture");
        json.Should().Be(Json);
    }

    /// <summary>
    /// Verifies that JSON values that are not valid keys are rejected.
    /// </summary>
    /// <param name="json">The JSON text to read.</param>
    [Theory]
    [InlineData("\"Not A Key\"")]
    [InlineData("42")]
    [InlineData("null")]
    public void Deserialize_InvalidJsonValue_ThrowsJsonException(string json)
    {
        // Act
        var act = () => JsonSerializer.Deserialize<ItemKind>(json);

        // Assert
        act.Should().Throw<JsonException>();
    }
}
