// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.Configuration;

namespace Stratos.MediaServer.Http;

/// <summary>Returns 410 Problem Details for a native API version whose configured removal date has arrived.</summary>
/// <param name="next">The next middleware.</param>
/// <param name="options">The retired version list.</param>
internal sealed class RetiredApiVersionMiddleware(RequestDelegate next, IOptions<ApiVersioningOptions> options)
{
    private const string ProblemType = "https://stratosmedia.eu/errors/api-version-retired";

    /// <summary>Checks the requested path before route matching.</summary>
    /// <param name="context">The request context.</param>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var segments = context.Request.Path.Value?.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments is { Length: >= 2 }
            && segments[0].Equals("api", StringComparison.OrdinalIgnoreCase)
            && options.Value.RetiredVersions?.FirstOrDefault(version => version.Version?.Equals(segments[1], StringComparison.OrdinalIgnoreCase) == true) is { } retired
            && DateOnly.TryParseExact(retired.Sunset, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var sunset))
        {
            var sunsetHeader = new DateTimeOffset(sunset.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)).ToString("R", CultureInfo.InvariantCulture);
            context.Response.Headers["Sunset"] = sunsetHeader;
            context.Response.Headers.Link = $"</api/{retired.Successor}>; rel=\"successor-version\"";
            await new ProblemResult(
                StatusCodes.Status410Gone,
                ProblemType,
                "API version retired",
                $"API version {retired.Version} has been retired. Upgrade to {retired.Successor}.",
                Code: "client_upgrade_required").ExecuteAsync(context).ConfigureAwait(false);
            return;
        }

        await next(context).ConfigureAwait(false);
    }
}
