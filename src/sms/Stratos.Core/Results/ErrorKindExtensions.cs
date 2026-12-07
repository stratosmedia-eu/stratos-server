// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Errors;

namespace Stratos.Core.Results;

/// <summary>Maps <see cref="ErrorKind"/> onto the public error catalog of the SDK.</summary>
public static class ErrorKindExtensions
{
    /// <summary>Gets the problem type URI that the API reports for an error of this kind.</summary>
    /// <param name="kind">The kind of the error.</param>
    /// <returns>One of the URIs in <see cref="ProblemTypes"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="kind"/> is not a defined value.</exception>
    public static string ToProblemType(this ErrorKind kind) => kind switch
    {
        ErrorKind.Validation => ProblemTypes.Validation,
        ErrorKind.NotFound => ProblemTypes.NotFound,
        ErrorKind.Conflict => ProblemTypes.Conflict,
        ErrorKind.Forbidden => ProblemTypes.Forbidden,
        ErrorKind.Unauthorized => ProblemTypes.Unauthorized,
        ErrorKind.Unprocessable => ProblemTypes.Unprocessable,
        ErrorKind.RateLimited => ProblemTypes.RateLimited,
        ErrorKind.Unexpected => ProblemTypes.Internal,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown error kind."),
    };
}
