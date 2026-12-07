// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Stratos.Sdk.Serialization;

/// <summary>
/// The JSON conventions of the Stratos API, as serializer options shared by the server and every
/// .NET client (api-conventions.md "Request / Response Conventions").
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>Property names are camelCase.</description></item>
/// <item><description>Properties that are <c>null</c> are omitted, never written as <c>"field": null</c>.</description></item>
/// <item><description>
/// SDK enums are camelCase strings. That comes from the <see cref="CamelCaseEnumConverter{TEnum}"/>
/// attribute on each enum, so it also holds with other options. An enum declared outside the SDK
/// needs the same attribute.
/// </description></item>
/// <item><description>
/// Dates are ISO 8601 in UTC with a <c>Z</c> suffix (<see cref="UtcDateTimeOffsetJsonConverter"/>).
/// </description></item>
/// <item><description>
/// Reading is strict about shape: <c>null</c> for a non-nullable property and a missing required
/// constructor parameter are errors. Unknown properties are ignored, so an older client can read a
/// newer server's responses.
/// </description></item>
/// <item><description>
/// <b>Rule for contract records that follows from the two points above:</b> a constructor parameter
/// that may be absent is nullable <i>and</i> has the default <c>null</c> (<c>string? CoverUrl = null</c>).
/// Without the default it would be required when reading, although it is omitted when writing.
/// </description></item>
/// <item><description>
/// <b>Rule for optional collections:</b> a non-nullable <c>init</c> member with a default is written as
/// <c>{ get; init =&gt; field = value ?? []; } = [];</c>. The source-generated reader assigns <c>null</c>
/// to an <c>init</c> member that is missing from the JSON, and the accessor turns that back into the default.
/// </description></item>
/// <item><description>Property names are case-sensitive when reading.</description></item>
/// </list>
/// <para>
/// SDK types are resolved through the source-generated <see cref="StratosJsonContext"/>. Other
/// types fall back to reflection where the runtime allows it; in a trimmed or AOT-compiled app, add
/// your own <see cref="JsonSerializerContext"/> to a copy from <see cref="CreateOptions"/>.
/// </para>
/// </remarks>
public static class StratosJson
{
    /// <summary>
    /// The shared, read-only options. Safe to use from any thread.
    /// </summary>
    public static JsonSerializerOptions Options { get; } = CreateReadOnlyOptions();

    /// <summary>
    /// Creates a new, editable copy of the conventions, for callers that need to add their own
    /// converters or type resolvers.
    /// </summary>
    /// <returns>Options with the Stratos conventions that can still be changed.</returns>
    public static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions();
        Apply(options);
        return options;
    }

    /// <summary>
    /// Applies the conventions to options that someone else created, such as the ones ASP.NET Core
    /// owns for request and response bodies. Whatever those options were set to before (web defaults
    /// read property names case-insensitively and numbers from strings) is replaced.
    /// </summary>
    /// <param name="options">The options to change. They must not be read-only yet.</param>
    /// <exception cref="InvalidOperationException">Thrown when <paramref name="options"/> is read-only.</exception>
    public static void Apply(JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        options.PropertyNameCaseInsensitive = false;
        options.NumberHandling = JsonNumberHandling.Strict;
        options.RespectNullableAnnotations = true;
        options.RespectRequiredConstructorParameters = true;
        options.Converters.Add(new UtcDateTimeOffsetJsonConverter());
        options.Converters.Add(new UtcDateTimeJsonConverter());

        // SDK types first, so they never go through reflection even when a reflection resolver is present.
        options.TypeInfoResolverChain.Insert(0, StratosJsonContext.Default);
        if (JsonSerializer.IsReflectionEnabledByDefault && !options.TypeInfoResolverChain.OfType<DefaultJsonTypeInfoResolver>().Any())
        {
            AddReflectionFallback(options);
        }
    }

    private static JsonSerializerOptions CreateReadOnlyOptions()
    {
        var options = CreateOptions();
        options.MakeReadOnly();
        return options;
    }

    [UnconditionalSuppressMessage(
        "Trimming",
        "IL2026:RequiresUnreferencedCode",
        Justification = "Only reached when JsonSerializer.IsReflectionEnabledByDefault is true, which is false in trimmed apps.")]
    [UnconditionalSuppressMessage(
        "AOT",
        "IL3050:RequiresDynamicCode",
        Justification = "Only reached when JsonSerializer.IsReflectionEnabledByDefault is true, which is false in AOT apps.")]
    private static void AddReflectionFallback(JsonSerializerOptions options)
        => options.TypeInfoResolverChain.Add(new DefaultJsonTypeInfoResolver());
}
