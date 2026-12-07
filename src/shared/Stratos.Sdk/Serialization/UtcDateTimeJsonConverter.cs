// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stratos.Sdk.Serialization;

/// <summary>
/// Writes a <see cref="DateTime"/> as ISO 8601 in UTC with a <c>Z</c> suffix, and reads any ISO 8601
/// date-time back as UTC.
/// </summary>
/// <remarks>
/// <para>
/// Writing: a local time is converted to UTC. A value of unspecified kind is taken to be UTC already.
/// </para>
/// <para>
/// Reading: a value with an offset (<c>+02:00</c>) is converted to UTC. A value without an offset is
/// taken to be UTC, so the result never depends on the time zone of the machine that reads it.
/// </para>
/// </remarks>
public sealed class UtcDateTimeJsonConverter : JsonConverter<DateTime>
{
    /// <inheritdoc/>
    /// <exception cref="JsonException">Thrown when the JSON value is not an ISO 8601 date-time string.</exception>
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => ReadUtc(ref reader);

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(ToUtc(value));
    }

    /// <summary>Reads an ISO 8601 date-time string as a UTC <see cref="DateTime"/>.</summary>
    /// <param name="reader">The reader, positioned on the value.</param>
    /// <returns>The value in UTC, with <see cref="DateTimeKind.Utc"/>.</returns>
    /// <exception cref="JsonException">Thrown when the JSON value is not an ISO 8601 date-time string.</exception>
    internal static DateTime ReadUtc(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.String && reader.TryGetDateTime(out var value))
        {
            return ToUtc(value);
        }

        throw new JsonException("The JSON value is not an ISO 8601 date-time string.");
    }

    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
