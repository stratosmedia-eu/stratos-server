// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;

namespace Stratos.MediaServer.Tests.Plugins;

/// <summary>Checks the JSON shape constraints used by the replayed responses in the pinned OpenAPI document.</summary>
internal static class JellyfinReplaySchema
{
    internal static void Check(JsonElement value, JsonElement schema, JsonElement document, string path = "$")
    {
        if (schema.TryGetProperty("$ref", out var reference))
        {
            var resolved = document;
            foreach (var part in (reference.GetString() ?? throw new InvalidDataException("Empty schema reference"))[2..].Split('/'))
            {
                resolved = resolved.GetProperty(part.Replace("~1", "/").Replace("~0", "~"));
            }

            Check(value, resolved, document, path);
            return;
        }

        if (value.ValueKind == JsonValueKind.Null && schema.TryGetProperty("nullable", out var nullable) && nullable.GetBoolean())
        {
            return;
        }

        if (schema.TryGetProperty("allOf", out var all))
        {
            foreach (var child in all.EnumerateArray())
            {
                Check(value, child, document, path);
            }
        }

        if (schema.TryGetProperty("type", out var type))
        {
            var matches = type.GetString() switch
            {
                "object" => value.ValueKind == JsonValueKind.Object,
                "array" => value.ValueKind == JsonValueKind.Array,
                "string" => value.ValueKind == JsonValueKind.String,
                "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
                "number" => value.ValueKind == JsonValueKind.Number,
                "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                _ => throw new InvalidDataException($"Unsupported schema type at {path}"),
            };
            Assert.True(matches, $"{path}: expected {type.GetString()}, got {value.ValueKind}");
        }

        if (schema.TryGetProperty("enum", out var allowed))
        {
            Assert.Contains(allowed.EnumerateArray(), candidate => candidate.GetRawText() == value.GetRawText());
        }

        if (value.ValueKind == JsonValueKind.Object)
        {
            if (schema.TryGetProperty("required", out var required))
            {
                foreach (var property in required.EnumerateArray())
                {
                    Assert.True(value.TryGetProperty(property.GetString() ?? string.Empty, out _), $"{path}: missing {property}");
                }
            }

            foreach (var property in value.EnumerateObject())
            {
                if (schema.TryGetProperty("properties", out var properties) && properties.TryGetProperty(property.Name, out var child))
                {
                    Check(property.Value, child, document, path + "." + property.Name);
                }
                else if (schema.TryGetProperty("additionalProperties", out var additional) && additional.ValueKind == JsonValueKind.Object)
                {
                    Check(property.Value, additional, document, path + "." + property.Name);
                }
            }
        }
        else if (value.ValueKind == JsonValueKind.Array && schema.TryGetProperty("items", out var items))
        {
            var index = 0;
            foreach (var item in value.EnumerateArray())
            {
                Check(item, items, document, $"{path}[{index++}]");
            }
        }
    }
}
