// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Validation;

/// <summary>
/// Checks a request body before the handler runs. Register one per request type; the endpoint opts in with
/// <see cref="ValidationEndpointExtensions.WithValidation{T}"/>.
/// </summary>
/// <typeparam name="T">The request type.</typeparam>
internal interface IRequestValidator<in T>
{
    /// <summary>Validates a request.</summary>
    /// <param name="request">The deserialized request.</param>
    /// <returns>
    /// The messages per field, keyed by the JSON property name (<c>name</c>, not <c>Name</c>); empty when the request is valid.
    /// </returns>
    IReadOnlyDictionary<string, string[]> Validate(T request);
}
