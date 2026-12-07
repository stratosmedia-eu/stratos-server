// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;

namespace Stratos.Core.Database;

/// <summary>
/// Converts the closed enums of the schema to the camelCase text the migrations guard with <c>CHECK … IN (…)</c>
/// (<c>video</c>, <c>smb</c>, <c>hdr10Plus</c>), and back. Both database providers store the same text.
/// </summary>
public static class EnumText
{
    /// <summary>Gets the stored text of an enum value.</summary>
    /// <typeparam name="TEnum">The enum type.</typeparam>
    /// <param name="value">The value.</param>
    /// <returns>The member name in camelCase.</returns>
    public static string ToText<TEnum>(TEnum value)
        where TEnum : struct, Enum =>
        JsonNamingPolicy.CamelCase.ConvertName(value.ToString());

    /// <summary>Reads an enum value from its stored text.</summary>
    /// <typeparam name="TEnum">The enum type.</typeparam>
    /// <param name="text">The text as stored.</param>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidDataException">Thrown when the text is not the stored form of a member.</exception>
    public static TEnum Parse<TEnum>(string text)
        where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(text, ignoreCase: true, out var value) && string.Equals(ToText(value), text, StringComparison.Ordinal)
            ? value
            : throw new InvalidDataException($"'{text}' is not a stored {typeof(TEnum).Name}.");
}
