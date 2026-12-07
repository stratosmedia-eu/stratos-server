// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.MediaServer.Http;

/// <summary>Turns the <c>Result</c> of a handler into the HTTP response (code-style.md, "Error Handling").</summary>
internal static class ResultHttpExtensions
{
    /// <summary>Maps a result without a value: 204 No Content on success, a problem on failure.</summary>
    /// <param name="result">The result of a command handler.</param>
    /// <returns>The response.</returns>
    public static IResult ToHttpResult(this Result result) =>
        result.IsSuccess ? Results.NoContent() : ProblemResult.From(result.Error);

    /// <summary>Maps a result with a value: 200 OK with the value on success, a problem on failure.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="result">The result of a handler.</param>
    /// <returns>The response.</returns>
    public static IResult ToHttpResult<T>(this Result<T> result) =>
        result.ToHttpResult(value => Results.Ok(value));

    /// <summary>Maps a result with a value, choosing the success response (for example 201 Created with a Location header).</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="result">The result of a handler.</param>
    /// <param name="onSuccess">Creates the response for the value.</param>
    /// <returns>The response.</returns>
    public static IResult ToHttpResult<T>(this Result<T> result, Func<T, IResult> onSuccess)
    {
        ArgumentNullException.ThrowIfNull(onSuccess);

        return result.IsSuccess ? onSuccess(result.Value) : ProblemResult.From(result.Error);
    }
}
