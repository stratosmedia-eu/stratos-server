// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Net.Http.Headers;

namespace Stratos.MediaServer.Security;

/// <summary>Refuses a request body of an unexpected media type on the native API (security.md "API Security", SECFIX-04).</summary>
internal static class RequestMediaTypeExtensions
{
    /// <summary>
    /// Answers 415 (turned into Problem Details by the status-code pages) to a <c>POST</c>, <c>PUT</c> or <c>PATCH</c> below
    /// <c>/api/v1</c> that has a body of any named type but JSON, an image (collection pictures), a form upload or raw bytes.
    /// A request without a body, and every other path, goes on untouched.
    /// </summary>
    /// <param name="app">The application.</param>
    /// <returns><paramref name="app"/>, for chaining.</returns>
    public static IApplicationBuilder UseRequestMediaTypeCheck(this IApplicationBuilder app)
    {
        return app.Use(async (context, next) =>
        {
            var request = context.Request;
            if (HasBody(request) && request.Path.StartsWithSegments("/api/v1", StringComparison.Ordinal) && !IsAllowed(request.ContentType))
            {
                context.Response.StatusCode = StatusCodes.Status415UnsupportedMediaType;
                return;
            }

            await next(context).ConfigureAwait(false);
        });
    }

    private static bool HasBody(HttpRequest request) =>
        (HttpMethods.IsPost(request.Method) || HttpMethods.IsPut(request.Method) || HttpMethods.IsPatch(request.Method))
        && (request.ContentLength > 0 || request.Headers.ContainsKey(HeaderNames.TransferEncoding));

    private static bool IsAllowed(string? contentType)
    {
        // No Content-Type at all is left to the route (a raw picture upload may omit it); only a named wrong type is refused.
        if (string.IsNullOrWhiteSpace(contentType))
        {
            return true;
        }

        if (!MediaTypeHeaderValue.TryParse(contentType, out var mediaType) || mediaType.MediaType.Value is not { } name)
        {
            return false;
        }

        return name.Equals("application/json", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("+json", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
            || name.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase)
            || name.Equals("application/octet-stream", StringComparison.OrdinalIgnoreCase);
    }
}
