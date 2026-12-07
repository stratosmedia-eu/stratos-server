// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Validation;

/// <summary>Opts an endpoint in to request validation.</summary>
internal static class ValidationEndpointExtensions
{
    /// <summary>
    /// Validates the request body of type <typeparamref name="T"/> with its <see cref="IRequestValidator{T}"/> and
    /// answers 400 with Problem Details when it finds errors.
    /// </summary>
    /// <typeparam name="T">The request type.</typeparam>
    /// <param name="builder">The endpoint.</param>
    /// <returns><paramref name="builder"/>, for chaining.</returns>
    public static RouteHandlerBuilder WithValidation<T>(this RouteHandlerBuilder builder)
        where T : class =>
        builder.AddEndpointFilter<ValidationFilter<T>>();
}
