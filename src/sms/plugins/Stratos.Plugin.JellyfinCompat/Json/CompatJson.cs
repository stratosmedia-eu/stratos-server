// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Stratos.Plugin.JellyfinCompat.Json;

/// <summary>
/// The JSON conventions of the Jellyfin API, used on the compat routes only: PascalCase property names,
/// identifiers without dashes, Jellyfin's time format, enums as names, absent values left out.
/// </summary>
/// <remarks>The native API keeps its own conventions (<c>StratosJson</c>, api-conventions.md); nothing here reaches <c>/api/v1</c>.</remarks>
internal static class CompatJson
{
    /// <summary>Gets the serializer options of the compat routes.</summary>
    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = null,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
            PropertyNameCaseInsensitive = true,
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        };
        options.Converters.Add(new GuidNConverter());
        options.Converters.Add(new JellyfinDateConverter());
        options.Converters.Add(new JsonStringEnumConverter());
        options.MakeReadOnly();
        return options;
    }
}
