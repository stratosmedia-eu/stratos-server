// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Results;

/// <summary>
/// The outcome of an operation that returns a value: the value, or an <see cref="Error"/>.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
/// <remarks>
/// <para>
/// Values and errors convert implicitly, so a method writes <c>return library;</c> or
/// <c>return LibraryErrors.NotFound(id);</c>. C# has no user-defined conversions from interface types:
/// for those, call <see cref="Result.Success{T}(T)"/>.
/// </para>
/// <para>
/// A success never carries <c>null</c>. <c>default(Result&lt;T&gt;)</c> is a failure with the
/// <c>result.uninitialized</c> error, so a forgotten assignment cannot pass for a success.
/// </para>
/// </remarks>
public readonly record struct Result<T>
{
    private static readonly Error _uninitialized = Error.Unexpected(
        "result.uninitialized",
        "The result was never assigned a value or an error.");

    private readonly T? _value;
    private readonly Error? _error;
    private readonly bool _isSuccess;

    internal Result(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        _value = value;
        _error = null;
        _isSuccess = true;
    }

    internal Result(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        _value = default;
        _error = error;
        _isSuccess = false;
    }

    /// <summary>Gets a value indicating whether the operation succeeded.</summary>
    public bool IsSuccess => _isSuccess;

    /// <summary>Gets a value indicating whether the operation failed.</summary>
    public bool IsFailure => !_isSuccess;

    /// <summary>Gets the value of a successful operation.</summary>
    /// <exception cref="InvalidOperationException">Thrown when the operation failed. The message names the error.</exception>
    public T Value => _isSuccess
        ? _value!
        : throw new InvalidOperationException($"A failed result has no value. Error: {Error}");

    /// <summary>Gets the error of a failed operation.</summary>
    /// <exception cref="InvalidOperationException">Thrown when the operation succeeded.</exception>
    public Error Error => _isSuccess
        ? throw new InvalidOperationException("A successful result has no error.")
        : _error ?? _uninitialized;

    /// <summary>Converts a value to a successful result.</summary>
    /// <param name="value">The value. Never <c>null</c>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="value"/> is <c>null</c>.</exception>
    public static implicit operator Result<T>(T value) => new(value);

    /// <summary>Converts an error to a failed result.</summary>
    /// <param name="error">Why the operation failed.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="error"/> is <c>null</c>.</exception>
    public static implicit operator Result<T>(Error error) => new(error);

    /// <summary>Turns the result into a single value by running one of two functions.</summary>
    /// <typeparam name="TOut">The type both functions return.</typeparam>
    /// <param name="onSuccess">Runs with the value when the operation succeeded.</param>
    /// <param name="onFailure">Runs with the error when the operation failed.</param>
    /// <returns>What the function that ran returned.</returns>
    /// <exception cref="ArgumentNullException">Thrown when a function is <c>null</c>.</exception>
    public TOut Match<TOut>(Func<T, TOut> onSuccess, Func<Error, TOut> onFailure)
    {
        ArgumentNullException.ThrowIfNull(onSuccess);
        ArgumentNullException.ThrowIfNull(onFailure);
        return _isSuccess ? onSuccess(_value!) : onFailure(Error);
    }

    /// <summary>Transforms the value of a success. A failure passes through with its error.</summary>
    /// <typeparam name="TOut">The type of the new value.</typeparam>
    /// <param name="map">Turns the value into the new value. Never returns <c>null</c>.</param>
    /// <returns>A success with the new value, or the original failure.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="map"/> is <c>null</c> or returns <c>null</c>.</exception>
    public Result<TOut> Map<TOut>(Func<T, TOut> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return _isSuccess ? new Result<TOut>(map(_value!)) : new Result<TOut>(Error);
    }

    /// <summary>Returns the outcome, for logs and debugging. The value itself is not printed.</summary>
    /// <returns><c>Success</c>, or <c>Failure(code: message)</c>.</returns>
    public override string ToString() => _isSuccess ? "Success" : $"Failure({Error})";
}
