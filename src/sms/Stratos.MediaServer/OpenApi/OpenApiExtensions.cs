// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Scalar.AspNetCore;
using Stratos.MediaServer.AdminListener;

namespace Stratos.MediaServer.OpenApi;

/// <summary>The OpenAPI document of the native API and, in Development, a UI to browse it.</summary>
internal static class OpenApiExtensions
{
    /// <summary>The path of the OpenAPI document (version 1 of the API).</summary>
    public const string DocumentPath = "/openapi/v1.json";

    /// <summary>Registers the OpenAPI document generator.</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddStratosOpenApi(this IServiceCollection services)
    {
        services.AddOpenApi(options =>
        {
            // The public document never names an administration route (D-37: nothing on the media port shows that an
            // admin API exists; client developers see only the media API).
            var include = options.ShouldInclude;
            options.ShouldInclude = description =>
                include(description) && !description.ActionDescriptor.EndpointMetadata.OfType<AdminRouteMetadata>().Any();
            options.AddSchemaTransformer(DescribeDatesAsStrings);
            options.AddSchemaTransformer(DescribeOmittedNullsAsOptional);
        });
        return services;
    }

    /// <summary>Describes date properties as <c>type: string, format: date-time</c> (see the body).</summary>
    private static Task DescribeDatesAsStrings(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        var type = Nullable.GetUnderlyingType(context.JsonTypeInfo.Type) ?? context.JsonTypeInfo.Type;
        if (type == typeof(DateTimeOffset) || type == typeof(DateTime))
        {
            var nullable = schema.Type is { } current && current.HasFlag(JsonSchemaType.Null);
            schema.Type = nullable ? JsonSchemaType.String | JsonSchemaType.Null : JsonSchemaType.String;
            schema.Format = "date-time";
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// The serializer omits properties that are null (<c>WhenWritingNull</c>, api-conventions.md), so in a response
    /// such a property is optional and never <c>null</c>: <c>profileId?: string</c>, not <c>null | string</c>.
    /// Request bodies are left as the generator wrote them, so they keep accepting <c>null</c>.
    /// </summary>
    private static Task DescribeOmittedNullsAsOptional(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        if (context.ParameterDescription is not null || schema.Properties is not { Count: > 0 } properties)
        {
            return Task.CompletedTask;
        }

        foreach (var (name, property) in properties)
        {
            if (property is OpenApiSchema { Type: { } type } concrete && type.HasFlag(JsonSchemaType.Null))
            {
                var rest = type & ~JsonSchemaType.Null;
                concrete.Type = rest == 0 ? null : rest;
                schema.Required?.Remove(name);
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>Maps <c>/openapi/v1.json</c>, and the Scalar UI at <c>/scalar</c> in Development only.</summary>
    /// <param name="app">The route builder of the host.</param>
    /// <returns><paramref name="app"/>, for chaining.</returns>
    public static IEndpointRouteBuilder MapStratosOpenApi(this IEndpointRouteBuilder app)
    {
        app.MapOpenApi();
        if (app.ServiceProvider.GetRequiredService<IHostEnvironment>().IsDevelopment())
        {
            app.MapScalarApiReference();
        }

        return app;
    }
}
