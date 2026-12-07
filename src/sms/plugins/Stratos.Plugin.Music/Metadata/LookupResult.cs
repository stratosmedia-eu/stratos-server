// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.Music.Metadata;

/// <summary>What an outside music service answered: a value, nothing, or no answer at all.</summary>
/// <typeparam name="T">The answer's type.</typeparam>
internal sealed record LookupResult<T>
    where T : class
{
    private LookupResult(T? value, bool isUnavailable, string? reason)
    {
        Value = value;
        IsUnavailable = isUnavailable;
        Reason = reason;
    }

    /// <summary>Gets the answer; <c>null</c> when nothing was found or the service did not answer.</summary>
    public T? Value { get; }

    /// <summary>Gets a value indicating whether the service could not be asked (switched off, unreachable, refusing); worth a retry later.</summary>
    public bool IsUnavailable { get; }

    /// <summary>Gets why the service was unavailable, for the log.</summary>
    public string? Reason { get; }

    /// <summary>Creates a found answer.</summary>
    /// <param name="value">The answer.</param>
    /// <returns>The result.</returns>
    public static LookupResult<T> Found(T value) => new(value ?? throw new ArgumentNullException(nameof(value)), false, null);

    /// <summary>Creates an answer of nothing found.</summary>
    /// <returns>The result.</returns>
    public static LookupResult<T> NotFound() => new(null, false, null);

    /// <summary>Creates a result of no answer.</summary>
    /// <param name="reason">Why, for the log.</param>
    /// <returns>The result.</returns>
    public static LookupResult<T> Unavailable(string reason) => new(null, true, reason);
}
