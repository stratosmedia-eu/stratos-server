// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Results;

/// <summary>
/// The outcome of an operation that returns no value: success, or an <see cref="Error"/>.
/// </summary>
/// <remarks>
/// <para>
/// An <see cref="Error"/> converts implicitly, so a method simply writes <c>return LibraryErrors.NotFound(id);</c>.
/// The static methods also create <see cref="Result{T}"/> values.
/// </para>
/// <para><c>default(Result)</c> is a success.</para>
/// </remarks>
public readonly record struct Result
{
    private readonly Error? _error;

    private Result(Error error) => _error = error;

    /// <summary>Gets a value indicating whether the operation succeeded.</summary>
    public bool IsSuccess => _error is null;

    /// <summary>Gets a value indicating whether the operation failed.</summary>
    public bool IsFailure => _error is not null;

    /// <summary>Gets the error of a failed operation.</summary>
    /// <exception cref="InvalidOperationException">Thrown when the operation succeeded.</exception>
    public Error Error => _error ?? throw new InvalidOperationException("A successful result has no error.");

    /// <summary>Creates a successful result.</summary>
    /// <returns>A successful result.</returns>
    public static Result Success() => default;

    /// <summary>Creates a successful result that carries a value.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">The value. Never <c>null</c>.</param>
    /// <returns>A successful result.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="value"/> is <c>null</c>.</exception>
    public static Result<T> Success<T>(T value) => new(value);

    /// <summary>Creates a failed result.</summary>
    /// <param name="error">Why the operation failed.</param>
    /// <returns>A failed result.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="error"/> is <c>null</c>.</exception>
    public static Result Failure(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new Result(error);
    }

    /// <summary>Creates a failed result for an operation that would have returned a value.</summary>
    /// <typeparam name="T">The type of the value the operation would have returned.</typeparam>
    /// <param name="error">Why the operation failed.</param>
    /// <returns>A failed result.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="error"/> is <c>null</c>.</exception>
    public static Result<T> Failure<T>(Error error) => new(error);

    /// <summary>Converts an error to a failed result.</summary>
    /// <param name="error">Why the operation failed.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="error"/> is <c>null</c>.</exception>
    public static implicit operator Result(Error error) => Failure(error);

    /// <summary>Turns the result into a single value by running one of two functions.</summary>
    /// <typeparam name="TOut">The type both functions return.</typeparam>
    /// <param name="onSuccess">Runs when the operation succeeded.</param>
    /// <param name="onFailure">Runs with the error when the operation failed.</param>
    /// <returns>What the function that ran returned.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a function is <c>null</c>.</exception>
    public TOut Match<TOut>(Func<TOut> onSuccess, Func<Error, TOut> onFailure)
    {
        ArgumentNullException.ThrowIfNull(onSuccess);
        ArgumentNullException.ThrowIfNull(onFailure);
        return _error is null ? onSuccess() : onFailure(_error);
    }

    /// <summary>Returns the outcome, for logs and debugging.</summary>
    /// <returns><c>Success</c>, or <c>Failure(code: message)</c>.</returns>
    public override string ToString() => _error is null ? "Success" : $"Failure({_error})";
}
