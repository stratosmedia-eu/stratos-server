// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Template;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.AdminListener;

namespace Stratos.MediaServer.Tests;

/// <summary>
/// Sends a request for an administration route to the host's administration port instead of the media port, so tests
/// written against one address keep working after the routes moved (ADMNET-01b, D-37). The real port check stays in
/// force: this handler only picks the port a well-behaved administration client would use.
/// </summary>
/// <param name="app">The started host, for its routes and its administration port.</param>
internal sealed class AdminPortRoutingHandler(WebApplication app) : DelegatingHandler(new HttpClientHandler())
{
    private readonly Lazy<AdminRoute[]> _routes = new(() => FindAdminRoutes(app));

    /// <inheritdoc/>
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.RequestUri is { IsAbsoluteUri: true } uri && IsAdminRoute(request.Method.Method, uri.AbsolutePath))
        {
            request.RequestUri = new UriBuilder(uri) { Port = app.Services.GetRequiredService<IOptions<AdminListenerOptions>>().Value.HttpPort }.Uri;
        }

        return base.SendAsync(request, cancellationToken);
    }

    private bool IsAdminRoute(string method, string path) =>
        Array.Exists(_routes.Value, route => route.Matches(method, path));

    private static AdminRoute[] FindAdminRoutes(WebApplication app)
    {
        var resolver = app.Services.GetRequiredService<IInlineConstraintResolver>();
        return app.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<AdminRouteMetadata>() is not null)
            .Select(endpoint => new AdminRoute(
                endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [],
                new TemplateMatcher(TemplateParser.Parse(endpoint.RoutePattern.RawText ?? string.Empty), new RouteValueDictionary()),
                endpoint.RoutePattern.ParameterPolicies.ToDictionary(
                    each => each.Key,
                    each => each.Value.Select(policy => policy.Content).OfType<string>().Select(content => resolver.ResolveConstraint(content)).OfType<IRouteConstraint>().ToArray())))
            .ToArray();
    }

    private sealed record AdminRoute(IReadOnlyList<string> Methods, TemplateMatcher Matcher, Dictionary<string, IRouteConstraint[]> Constraints)
    {
        public bool Matches(string method, string path)
        {
            if (Methods.Count > 0 && !Methods.Contains(method, StringComparer.OrdinalIgnoreCase))
            {
                return false;
            }

            var values = new RouteValueDictionary();
            return Matcher.TryMatch(path, values)
                && Constraints.All(each => each.Value.All(constraint => constraint.Match(null, null, each.Key, values, RouteDirection.IncomingRequest)));
        }
    }
}
