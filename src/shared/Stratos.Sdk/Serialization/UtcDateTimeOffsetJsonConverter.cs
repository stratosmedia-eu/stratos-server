// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stratos.Sdk.Serialization;

/// <summary>
/// Writes a <see cref="DateTimeOffset"/> as ISO 8601 in UTC with a <c>Z</c> suffix
/// (<c>2025-10-01T14:30:00Z</c>), and reads any ISO 8601 date-time back with a zero offset.
/// </summary>
/// <remarks>
/// The built-in converter writes UTC as <c>+00:00</c> and keeps other offsets as they are. The API
/// always uses UTC with <c>Z</c> (api-conventions.md), so this converter replaces it. Reading follows
/// the rules of <see cref="UtcDateTimeJsonConverter"/>: a value without an offset is taken to be UTC.
/// </remarks>
public sealed class UtcDateTimeOffsetJsonConverter : JsonConverter<DateTimeOffset>
{
    /// <inheritdoc/>
    /// <exception cref="JsonException">Thrown when the JSON value is not an ISO 8601 date-time string.</exception>
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => new(UtcDateTimeJsonConverter.ReadUtc(ref reader));

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.UtcDateTime);
    }
}
