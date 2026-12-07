// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Sdk.Errors;

namespace Stratos.MediaServer.Http;

/// <summary>The HTTP side of <see cref="ErrorKind"/>: status codes and titles. Core knows nothing about HTTP.</summary>
internal static class ProblemTypeMap
{
    /// <summary>The problem type of a validation failure.</summary>
    public const string Validation = ProblemTypes.Validation;

    /// <summary>Gets the HTTP status code for an error kind.</summary>
    /// <param name="kind">The kind of the error.</param>
    /// <returns>The status code (api-conventions.md).</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="kind"/> is not a defined value.</exception>
    public static int ToStatusCode(this ErrorKind kind) => kind switch
    {
        ErrorKind.Validation => StatusCodes.Status400BadRequest,
        ErrorKind.Unauthorized => StatusCodes.Status401Unauthorized,
        ErrorKind.Forbidden => StatusCodes.Status403Forbidden,
        ErrorKind.NotFound => StatusCodes.Status404NotFound,
        ErrorKind.Conflict => StatusCodes.Status409Conflict,
        ErrorKind.Unprocessable => StatusCodes.Status422UnprocessableEntity,
        ErrorKind.RateLimited => StatusCodes.Status429TooManyRequests,
        ErrorKind.Unexpected => StatusCodes.Status500InternalServerError,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown error kind."),
    };

    /// <summary>Gets the fixed title that goes with the problem type of an error kind.</summary>
    /// <param name="kind">The kind of the error.</param>
    /// <returns>The title.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="kind"/> is not a defined value.</exception>
    public static string ToTitle(this ErrorKind kind) => kind switch
    {
        ErrorKind.Validation => "Invalid request",
        ErrorKind.Unauthorized => "Not signed in",
        ErrorKind.Forbidden => "Not allowed",
        ErrorKind.NotFound => "Not found",
        ErrorKind.Conflict => "Conflict",
        ErrorKind.Unprocessable => "Cannot be processed",
        ErrorKind.RateLimited => "Too many requests",
        ErrorKind.Unexpected => "Internal server error",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown error kind."),
    };

    /// <summary>Gets the problem type for a status code that the framework produced itself (an unknown route, a bad method).</summary>
    /// <param name="status">The HTTP status code.</param>
    /// <returns>A type from <see cref="ProblemTypes"/>, or <see cref="ProblemTypes.AboutBlank"/> when there is no matching one.</returns>
    public static string ForStatus(int status) => status switch
    {
        StatusCodes.Status400BadRequest => ProblemTypes.Validation,
        StatusCodes.Status401Unauthorized => ProblemTypes.Unauthorized,
        StatusCodes.Status403Forbidden => ProblemTypes.Forbidden,
        StatusCodes.Status404NotFound => ProblemTypes.NotFound,
        StatusCodes.Status409Conflict => ProblemTypes.Conflict,
        StatusCodes.Status422UnprocessableEntity => ProblemTypes.Unprocessable,
        StatusCodes.Status429TooManyRequests => ProblemTypes.RateLimited,
        StatusCodes.Status503ServiceUnavailable => ProblemTypes.Unavailable,
        >= 500 => ProblemTypes.Internal,
        _ => ProblemTypes.AboutBlank,
    };
}
