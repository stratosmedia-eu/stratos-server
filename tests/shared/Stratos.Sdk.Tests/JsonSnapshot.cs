// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Tests;

/// <summary>
/// Plain-JSON snapshot check for contract types: the exact wire form, a round trip, and the
/// source-generated path.
/// </summary>
internal static class JsonSnapshot
{
    /// <summary>
    /// Asserts that <paramref name="value"/> serializes to exactly <paramref name="expectedJson"/>
    /// (whitespace aside, property order included), reads back as an equivalent value, and
    /// serializes the same way through <see cref="StratosJsonContext"/>.
    /// </summary>
    /// <typeparam name="T">The contract type.</typeparam>
    /// <param name="value">The value to serialize.</param>
    /// <param name="expectedJson">The expected JSON, formatted freely.</param>
    public static void ShouldMatch<T>(T value, string expectedJson)
    {
        using var expected = JsonDocument.Parse(expectedJson);
        var expectedCompact = JsonSerializer.Serialize(expected.RootElement);

        var json = JsonSerializer.Serialize(value, StratosJson.Options);
        json.Should().Be(expectedCompact);

        var back = JsonSerializer.Deserialize<T>(json, StratosJson.Options);
        back.Should().BeEquivalentTo(value, options => options.PreferringRuntimeMemberTypes());

        var typeInfo = StratosJsonContext.Default.GetTypeInfo(typeof(T));
        typeInfo.Should().NotBeNull($"{typeof(T).Name} must be registered on {nameof(StratosJsonContext)}");
        JsonSerializer.Serialize(value, (JsonTypeInfo<T>)typeInfo).Should().Be(json);
    }
}
