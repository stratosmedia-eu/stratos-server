// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.AdminListener;

/// <summary>Puts endpoints on the administration port.</summary>
internal static class AdminRouteExtensions
{
    /// <summary>
    /// Maps the endpoints on the administration port only: there they answer callers on the home network, and on
    /// every other port they do not exist (404).
    /// </summary>
    /// <typeparam name="TBuilder">The endpoint or group builder.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns><paramref name="builder"/>, for chaining.</returns>
    public static TBuilder OnAdminListener<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.WithMetadata(AdminRouteMetadata.Instance);
        return builder;
    }
}
