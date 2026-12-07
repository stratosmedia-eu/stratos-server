// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Stratos.Sdk.Playback;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Tests.Playback;

/// <summary>The JSON form of the quality steps (<c>GET /api/v1/items/{id}/quality-options</c>).</summary>
public sealed class QualityOptionsResponseTests
{
    /// <summary>Verifies camelCase names, a string kind, and that empty fields are left out.</summary>
    [Fact]
    public void Serialize_Steps_UsesCamelCaseAndOmitsNulls()
    {
        // Arrange
        var response = new QualityOptionsResponse([
            new QualityOptionDto("auto", QualityOptionKind.Auto),
            new QualityOptionDto("1080p", QualityOptionKind.Cap, 1080, 8_000_000),
        ]);

        // Act
        var json = JsonSerializer.Serialize(response, StratosJson.Options);
        var back = JsonSerializer.Deserialize<QualityOptionsResponse>(json, StratosJson.Options)!;

        // Assert
        json.Should().Be("{\"options\":[{\"name\":\"auto\",\"kind\":\"auto\"},{\"name\":\"1080p\",\"kind\":\"cap\",\"height\":1080,\"maxBitrate\":8000000}]}");
        back.Options.Should().Equal(response.Options);
    }
}
