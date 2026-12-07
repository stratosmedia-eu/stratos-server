// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stratos.Sdk.Serialization;

/// <summary>
/// Serializes an enum as a camelCase string, for example <c>MediaType.Audiobook</c> as <c>"audiobook"</c>.
/// </summary>
/// <typeparam name="TEnum">The enum type to convert.</typeparam>
/// <remarks>
/// <para>
/// Every SDK enum carries this converter in a <see cref="JsonConverterAttribute"/>, so it serializes
/// the same way with any <see cref="JsonSerializerOptions"/>, including ones a third party builds.
/// </para>
/// <para>
/// Reading ignores case (<c>"Video"</c> and <c>"video"</c> both work). Numbers are rejected in both
/// directions, because the numeric values of SDK enums are not part of the contract.
/// </para>
/// </remarks>
public sealed class CamelCaseEnumConverter<TEnum>()
    : JsonStringEnumConverter<TEnum>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
    where TEnum : struct, Enum;
