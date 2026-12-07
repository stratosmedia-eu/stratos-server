// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;
using Stratos.Sdk.Items;

namespace Stratos.Sdk.Serialization;

/// <summary>
/// Serializes <see cref="ExternalIdsDto"/> as a flat JSON object of provider keys and identifier strings.
/// </summary>
public sealed class ExternalIdsJsonConverter : JsonConverter<ExternalIdsDto>
{
    /// <inheritdoc/>
    /// <exception cref="JsonException">
    /// Thrown when the JSON value is not an object whose values are all strings.
    /// </exception>
    public override ExternalIdsDto Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("External IDs must be a JSON object.");
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var provider = reader.GetString()!;
            if (!reader.Read() || reader.TokenType != JsonTokenType.String)
            {
                throw new JsonException("An external ID must be a JSON string.");
            }

            values[provider] = reader.GetString()!;
        }

        return reader.TokenType == JsonTokenType.EndObject
            ? new ExternalIdsDto(values)
            : throw new JsonException("External IDs must be a JSON object.");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, ExternalIdsDto value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        writer.WriteStartObject();
        foreach (var (provider, id) in value.Values.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            writer.WriteString(provider, id);
        }

        writer.WriteEndObject();
    }
}
