// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Stratos.Plugin.JellyfinCompat.Json;

namespace Stratos.Plugin.JellyfinCompat.Tests;

/// <summary>Tests the JSON conventions of the compat routes.</summary>
public sealed class CompatJsonTests
{
    private sealed record Sample(Guid ItemId, DateTimeOffset DateCreated, string? Overview, DayOfWeek Day);

    /// <summary>Verifies Jellyfin's conventions on output: PascalCase, identifiers without dashes, UTC times with seven digits, enum names, no nulls.</summary>
    [Fact]
    public void Serialize_Sample_FollowsJellyfinsConventions()
    {
        // Arrange
        var sample = new Sample(
            Guid.Parse("0199c1a0-0000-7000-8000-000000000010"),
            new DateTimeOffset(2026, 10, 11, 20, 30, 15, TimeSpan.FromHours(2)).AddTicks(1234567),
            null,
            DayOfWeek.Sunday);

        // Act
        var json = JsonSerializer.Serialize(sample, CompatJson.Options);

        // Assert
        json.Should().Be("{\"ItemId\":\"0199c1a0000070008000000000000010\",\"DateCreated\":\"2026-10-11T18:30:15.1234567Z\",\"Day\":\"Sunday\"}");
    }

    /// <summary>Verifies that identifiers are read with and without dashes, and property names in any case.</summary>
    /// <param name="json">The document a client might send.</param>
    [Theory]
    [InlineData("{\"ItemId\":\"0199c1a0000070008000000000000010\",\"DateCreated\":\"2026-10-11T18:30:15.0000000Z\",\"Day\":\"Sunday\"}")]
    [InlineData("{\"itemId\":\"0199c1a0-0000-7000-8000-000000000010\",\"dateCreated\":\"2026-10-11T20:30:15+02:00\",\"day\":\"Sunday\"}")]
    public void Deserialize_EitherIdentifierForm_ReadsTheSameValue(string json)
    {
        // Act
        var sample = JsonSerializer.Deserialize<Sample>(json, CompatJson.Options);

        // Assert
        sample.Should().Be(new Sample(
            Guid.Parse("0199c1a0-0000-7000-8000-000000000010"),
            new DateTimeOffset(2026, 10, 11, 18, 30, 15, TimeSpan.Zero),
            null,
            DayOfWeek.Sunday));
    }

    /// <summary>Verifies that a value that is not an identifier is refused instead of read as an empty one.</summary>
    [Fact]
    public void Deserialize_NotAnIdentifier_Throws()
    {
        // Act
        var act = () => JsonSerializer.Deserialize<Sample>("{\"ItemId\":\"nope\"}", CompatJson.Options);

        // Assert
        act.Should().Throw<JsonException>();
    }
}
