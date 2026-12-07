// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stratos.Plugin.JellyfinCompat.Json;

/// <summary>Writes identifiers the way Jellyfin does, as 32 hexadecimal digits without dashes, and reads both forms.</summary>
internal sealed class GuidNConverter : JsonConverter<Guid>
{
    /// <inheritdoc/>
    public override Guid Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        Guid.TryParse(reader.GetString(), out var value)
            ? value
            : throw new JsonException("The value is not an identifier.");

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, Guid value, JsonSerializerOptions options)
    {
        Span<char> digits = stackalloc char[32];
        value.TryFormat(digits, out _, "N");
        writer.WriteStringValue(digits);
    }
}
