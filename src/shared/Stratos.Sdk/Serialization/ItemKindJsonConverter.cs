// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stratos.Sdk.Serialization;

/// <summary>
/// Serializes an <see cref="ItemKind"/> as its string key, for example <c>"episode"</c>.
/// </summary>
public sealed class ItemKindJsonConverter : JsonConverter<ItemKind>
{
    /// <inheritdoc/>
    /// <exception cref="JsonException">
    /// Thrown when the JSON value is not a string or is not a valid item kind key.
    /// </exception>
    public override ItemKind Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String && ItemKind.TryCreate(reader.GetString(), out var kind))
        {
            return kind;
        }

        throw new JsonException("The JSON value is not a valid item kind key.");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, ItemKind value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.Value);
    }
}
