// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Http;

namespace Stratos.MediaServer.Validation;

/// <summary>Endpoint filter that runs the <see cref="IRequestValidator{T}"/> of the endpoint's request argument.</summary>
/// <typeparam name="T">The request type.</typeparam>
internal sealed class ValidationFilter<T> : IEndpointFilter
    where T : class
{
    /// <inheritdoc/>
    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var request = context.Arguments.OfType<T>().FirstOrDefault();
        if (request is null)
        {
            return next(context);
        }

        var errors = context.HttpContext.RequestServices.GetRequiredService<IRequestValidator<T>>().Validate(request);
        return errors.Count == 0
            ? next(context)
            : ValueTask.FromResult<object?>(ProblemResult.Validation(errors));
    }
}
